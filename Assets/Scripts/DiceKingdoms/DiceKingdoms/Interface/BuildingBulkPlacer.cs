using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using Utility.UI;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Places walls and other bulk types along L-shaped paths: first click starts a path at the pointed tile, each further
	// click on another tile ends the segment there and starts the next one, a click on the segment's start places all.
	// R flips the L (long axis first or short axis first). Cost = type.cost x BulkCount.
	public class BuildingBulkPlacer : MonoBehaviour
	{
		private readonly struct Path
		{
			public int2 Start { get; }

			public int2 End { get; }

			private bool Rotate { get; }

			public Path Rotated => new Path(Start, End, !Rotate);

			public Path(int2 position)
			{
				Start = position;
				End = position;
				Rotate = false;
			}

			private Path(int2 start, int2 end, bool rotate)
			{
				Start = start;
				End = end;
				Rotate = rotate;
			}

			// Start, then along the long axis (the short one when rotated) while that brings the tile closer to End,
			// then along the other axis.
			public IEnumerable<int2> Positions()
			{
				int2 current = Start;
				int2 delta = End - Start;
				int2 sign = new int2(Sign(delta.x), Sign(delta.y));
				bool xLonger = math.abs(delta.y) <= math.abs(delta.x);
				int2 dirLong;
				int2 dirShort;
				if (xLonger == Rotate)
				{
					dirLong = new int2(0, sign.y);
					dirShort = new int2(sign.x, 0);
				}
				else
				{
					dirLong = new int2(sign.x, 0);
					dirShort = new int2(0, sign.y);
				}
				yield return current;
				while (math.dot(End - current, dirLong) > 0)
				{
					current += dirLong;
					yield return current;
				}
				while (math.dot(End - current, dirShort) >= 1)
				{
					current += dirShort;
					yield return current;
				}
			}

			public Path WithEnd(int2 end)
			{
				return new Path(Start, end, Rotate);
			}

			private static int Sign(int x)
			{
				return x < 1 ? (x < 0 ? -1 : 0) : 1;
			}
		}

		[Header("References")]
		[SerializeField]
		private TilePointer tilePointer;

		[SerializeField]
		private AvailableActions availableActions;

		[SerializeField]
		private ToolTip costToolTip;

		[SerializeField]
		private CursorVariation buildCursor;

		[SerializeField]
		[Header("Sounds")]
		private Sound placeSound;

		[SerializeField]
		private Sound rotateSound;

		[Header("Events")]
		[SerializeField]
		private UnityEvent<Building[]> onPlace;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference rotateAction;

		[SerializeField]
		private InputActionReference placeAction;

		private AudioSources audioSources;

		private Interface @interface;

		private List<BuildingVisual> buildingPreviews;

		private List<Building> currentBuildings;

		private BuildingType currentBuildingType;

		private Island island;

		private List<Path> paths;

		private Path? currentPathOpt;

		private bool valid;

		[HideInInspector]
		public bool canAfford;

		private AvailableActions.Action rotateAvailable;

		private CursorHelper.Override? cursorOverride;

		// Rebuild: cached input callbacks, a set of taken tiles (the original searched the list per tile), and the cost
		// tooltip / preview colours refreshed only when the building list, validity or count changes.
		private Action<InputAction.CallbackContext> inputPlace;

		private Action<InputAction.CallbackContext> inputRotate;

		private readonly HashSet<int2> takenTiles = new HashSet<int2>();

		private readonly List<Building> lastBuildings = new List<Building>();

		private bool lastValid;

		private int lastCostCount = -1;

		private bool costToolTipActive = true;

		private bool visualsDirty = true;

		public BuildingType CurrentBuildingType => currentBuildingType;

		public int CurrentBulkSize => currentBuildings.Count;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			@interface = GetComponentInParent<Interface>();
			buildingPreviews = new List<BuildingVisual>();
			currentBuildings = new List<Building>();
			paths = new List<Path>();
			rotateAvailable = rotateAction.AvailableAction("rotate");
			inputPlace = InputPlace;
			inputRotate = InputRotate;
		}

		protected void Update()
		{
			UpdateCurrentBuildings();
			UpdateVisuals();
			if (!tilePointer.selection.HasValue || currentBuildingType == null)
			{
				EndCursorOverride();
			}
			else if (!cursorOverride.HasValue)
			{
				cursorOverride = CursorHelper.StartOverride(buildCursor, 0f);
			}
		}

		protected void OnEnable()
		{
			rotateAction.action.performed += inputRotate;
			placeAction.action.performed += inputPlace;
		}

		protected void OnDisable()
		{
			availableActions.Unavailable(rotateAvailable);
			SetCostToolTipActive(false);
			rotateAction.action.performed -= inputRotate;
			placeAction.action.performed -= inputPlace;
			EndCursorOverride();
		}

		public void SetCurrentBuildingType(BuildingType buildingType)
		{
			currentBuildingType = buildingType;
			for (int i = 0; i < buildingPreviews.Count; i++)
			{
				Pool.Free(buildingPreviews[i]);
			}
			buildingPreviews.Clear();
			paths.Clear();
			currentPathOpt = null;
			availableActions.Unavailable(rotateAvailable);
			canAfford = true;
			island = @interface.Island;
			visualsDirty = true;
		}

		private void InputPlace(InputAction.CallbackContext context)
		{
			Place();
		}

		private void InputRotate(InputAction.CallbackContext context)
		{
			Rotate();
		}

		// First click starts a path on the own island; a click on another tile closes the segment and starts the next
		// one at its end; a click where the segment started places everything (when valid).
		private void Place()
		{
			if (currentBuildingType == null)
			{
				return;
			}
			if (!currentPathOpt.HasValue)
			{
				TilePointer.Selection? selection = tilePointer.selection;
				if (selection.HasValue && selection.GetValueOrDefault().island == island)
				{
					currentPathOpt = new Path(selection.GetValueOrDefault().position);
					availableActions.Available(rotateAvailable);
				}
				return;
			}
			if (!valid)
			{
				return;
			}
			Path path = currentPathOpt.GetValueOrDefault();
			if (path.Start.x != path.End.x || path.Start.y != path.End.y)
			{
				paths.Add(path);
				currentPathOpt = new Path(path.End);
				return;
			}
			audioSources.Play(placeSound, null);
			onPlace.Invoke(currentBuildings.ToArray());
			availableActions.Unavailable(rotateAvailable);
		}

		private void Rotate()
		{
			if (currentBuildingType == null || !currentPathOpt.HasValue)
			{
				return;
			}
			audioSources.Play(rotateSound, null);
			currentPathOpt = currentPathOpt.GetValueOrDefault().Rotated;
		}

		// Buildings on the finished segments then the current one (a tile is used once); without a path, one building
		// at the pointed tile of the own island. valid = canAfford and every building placeable on the island grid.
		private void UpdateCurrentBuildings()
		{
			currentBuildings.Clear();
			takenTiles.Clear();
			if (currentBuildingType == null)
			{
				SetCostToolTipActive(false);
				valid = canAfford;
				return;
			}
			TilePointer.Selection? selection = tilePointer.selection;
			bool onIsland = selection.HasValue && selection.GetValueOrDefault().island == island;
			if (!currentPathOpt.HasValue)
			{
				if (onIsland)
				{
					AddBuilding(selection.GetValueOrDefault().position);
				}
				SetCostToolTipActive(false);
			}
			else
			{
				if (onIsland)
				{
					currentPathOpt = currentPathOpt.GetValueOrDefault().WithEnd(selection.GetValueOrDefault().position);
				}
				for (int p = 0; p < paths.Count; p++)
				{
					foreach (int2 position in paths[p].Positions())
					{
						AddBuilding(position);
					}
				}
				foreach (int2 position in currentPathOpt.GetValueOrDefault().Positions())
				{
					AddBuilding(position);
				}
				SetCostToolTipActive(true);
				int count = BuildData.BulkCount(currentBuildingType, currentBuildings.Count);
				if (count != lastCostCount)
				{
					lastCostCount = count;
					costToolTip.Text = new StructuredText($"{count * currentBuildingType.cost}");
				}
				Mouse mouse = Mouse.current;
				if (mouse != null)
				{
					float2 pointer = mouse.position.ReadValue();
					costToolTip.SetScreenPosition(new float2(math.round(pointer.x), math.round(pointer.y) + 16f));
				}
			}
			valid = canAfford;
			IslandGrid grid = island.grid;
			for (int i = 0; i < currentBuildings.Count; i++)
			{
				valid &= grid.CanPlaceBuilding(currentBuildings[i]);
			}
		}

		private void AddBuilding(int2 position)
		{
			if (!takenTiles.Add(position))
			{
				return;
			}
			currentBuildings.Add(new Building
			{
				type = currentBuildingType,
				transform = new GridTransform(position, default(GridTransform.Orientation)),
				health = currentBuildingType.health
			});
		}

		// One pooled preview per building (connected walls join their neighbours in the list and fortifications on the
		// grid); colour from the pointer style; extra previews hidden.
		private void UpdateVisuals()
		{
			bool changed = visualsDirty || valid != lastValid || currentBuildings.Count != lastBuildings.Count;
			if (!changed)
			{
				for (int i = 0; i < currentBuildings.Count; i++)
				{
					if (currentBuildings[i] != lastBuildings[i])
					{
						changed = true;
						break;
					}
				}
			}
			if (!changed)
			{
				return;
			}
			visualsDirty = false;
			lastValid = valid;
			lastBuildings.Clear();
			lastBuildings.AddRange(currentBuildings);
			IslandGrid grid = island != null ? island.grid : null;
			for (int i = 0; i < currentBuildings.Count; i++)
			{
				BuildingVisual preview;
				if (i < buildingPreviews.Count)
				{
					preview = buildingPreviews[i];
				}
				else
				{
					preview = Pool.Allocate(Player.LocalPlayer.Skins.GetBuildingVisualPrefab(currentBuildingType), transform);
					preview.SetHealth(1f, 0);
					preview.name = string.Format("Visual {0}", i);
					buildingPreviews.Add(preview);
				}
				preview.gameObject.SetActive(true);
				Building building = currentBuildings[i];
				preview.Apply(building, grid, true);
				if (preview is BuildingVisualConnect connect)
				{
					GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
					for (int o = 0; o < orientations.Length; o++)
					{
						GridTransform.Orientation orientation = orientations[o];
						int2 neighbor = building.transform.position + orientation.Direction;
						bool connected = false;
						Building.Id? id = grid.BuildingAt(neighbor);
						if (id.HasValue)
						{
							Building? other = grid.GetBuilding(id.GetValueOrDefault());
							connected = other.HasValue && other.GetValueOrDefault().type != null && other.GetValueOrDefault().type.fortification;
						}
						if (!connected)
						{
							connected = IsBuildingAt(i - 1, neighbor) || IsBuildingAt(i + 1, neighbor);
						}
						connect.SetConnected(orientation, connected);
					}
				}
				tilePointer.CurrentStyle = valid ? TilePointer.Style.VALID : TilePointer.Style.INVALID;
				preview.ColoredPaper.Tint(tilePointer.PreviewTint);
			}
			for (int i = currentBuildings.Count; i < buildingPreviews.Count; i++)
			{
				buildingPreviews[i].gameObject.SetActive(false);
			}
		}

		private bool IsBuildingAt(int index, int2 position)
		{
			if (index < 0 || index >= currentBuildings.Count)
			{
				return false;
			}
			int2 p = currentBuildings[index].transform.position;
			return p.x == position.x && p.y == position.y;
		}

		private void SetCostToolTipActive(bool active)
		{
			if (costToolTipActive != active)
			{
				costToolTipActive = active;
				costToolTip.gameObject.SetActive(active);
				lastCostCount = -1;
			}
		}

		private void EndCursorOverride()
		{
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.Value);
				cursorOverride = null;
			}
		}
	}
}
