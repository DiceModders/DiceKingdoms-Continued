using System;
using System.Collections;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Click a building to select it (outline cursor + indicators), click it again or Esc to deselect. Clicking empty
	// ground deselects, except during combat planning.
	public class BuildingSelector : MonoBehaviour
	{
		public struct BuildingOnIsland
		{
			public Island island;

			public Building.Id buildingId;

			public bool Equals(BuildingOnIsland other)
			{
				return ReferenceEquals(island, other.island) && buildingId.Equals(other.buildingId);
			}

			public override bool Equals(object obj)
			{
				return obj is BuildingOnIsland other && Equals(other);
			}

			public override int GetHashCode()
			{
				return ((island != null ? island.GetHashCode() : 0) * 397) ^ buildingId.value;
			}

			public static bool operator ==(BuildingOnIsland left, BuildingOnIsland right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(BuildingOnIsland left, BuildingOnIsland right)
			{
				return !left.Equals(right);
			}
		}

		[SerializeField]
		private TilePointer tilePointer;

		[SerializeField]
		private TileCursor tileCursorPrefab;

		[SerializeField]
		private Transform cursorsHolder;

		[SerializeField]
		private Color cursorColor;

		[SerializeField]
		[Header("Inputs")]
		private InputActionReference selectAction;

		[SerializeField]
		private InputActionReference cancelAction;

		private readonly Dictionary<BuildingOnIsland, TileCursor> cursors = new Dictionary<BuildingOnIsland, TileCursor>();

		private BuildingIndicator.Client[] buildingIndicators;

		private BuildingOnIsland? selectedBuilding;

		// Rebuild: cached input callbacks and a guard against double subscription.
		private Action<InputAction.CallbackContext> inputSelect;

		private Action<InputAction.CallbackContext> inputCancel;

		private bool subscribed;

		/// <summary>Rebuild (built-in Tweaks burn key): the tile pointer this selector reads.</summary>
		public TilePointer Pointer => tilePointer;

		public BuildingOnIsland? SelectedBuilding
		{
			get => selectedBuilding;
			private set
			{
				selectedBuilding = value;
				for (int i = 0; i < buildingIndicators.Length; i++)
				{
					BuildingIndicator.Client indicator = buildingIndicators[i];
					Building? building = value.HasValue ? value.Value.island.grid.GetBuilding(value.Value.buildingId) : null;
					if (building.HasValue)
					{
						indicator.SetSelected(value.Value.island, building.Value.type, building.Value.transform, false);
					}
					else
					{
						indicator.Cancel();
					}
				}
			}
		}

		protected void Awake()
		{
			BuildingIndicator[] indicators = FindObjectsByType<BuildingIndicator>(FindObjectsSortMode.None);
			buildingIndicators = new BuildingIndicator.Client[indicators.Length];
			for (int i = 0; i < indicators.Length; i++)
			{
				buildingIndicators[i] = indicators[i].NewClient();
			}
			inputSelect = InputSelect;
			inputCancel = InputCancel;
		}

		// Inputs are bound one frame later, so the click that enabled the selector does not select at once.
		protected void OnEnable()
		{
			StartCoroutine(SubscribeNextFrame());
		}

		private IEnumerator SubscribeNextFrame()
		{
			yield return null;
			if (!isActiveAndEnabled || subscribed)
			{
				yield break;
			}
			subscribed = true;
			selectAction.action.performed += inputSelect;
			cancelAction.action.performed += inputCancel;
		}

		protected void OnDisable()
		{
			Deselect();
			subscribed = false;
			selectAction.action.performed -= inputSelect;
			cancelAction.action.performed -= inputCancel;
		}

		// A selected building that disappeared (burnt, destroyed, synced away) is deselected.
		protected void Update()
		{
			while (selectedBuilding.HasValue)
			{
				BuildingOnIsland selected = selectedBuilding.Value;
				if (selected.island.grid.GetBuilding(selected.buildingId).HasValue)
				{
					return;
				}
				Deselect();
			}
		}

		public void Deselect()
		{
			if (!selectedBuilding.HasValue)
			{
				return;
			}
			RemoveCursor(selectedBuilding.Value);
			SelectedBuilding = null;
		}

		public void Select(BuildingOnIsland buildingOnIsland)
		{
			Deselect();
			AddCursor(buildingOnIsland);
			SelectedBuilding = buildingOnIsland;
		}

		private void ToggleSelect(BuildingOnIsland buildingOnIsland)
		{
			if (selectedBuilding.HasValue && selectedBuilding.Value == buildingOnIsland)
			{
				Deselect();
				return;
			}
			Select(buildingOnIsland);
		}

		private void InputSelect(InputAction.CallbackContext context)
		{
			if (!tilePointer.selection.HasValue)
			{
				return;
			}
			TilePointer.Selection selection = tilePointer.selection.Value;
			Building.Id? buildingId = selection.island.grid.BuildingAt(selection.position);
			if (buildingId.HasValue)
			{
				ToggleSelect(new BuildingOnIsland { island = selection.island, buildingId = buildingId.Value });
			}
			else if (Player.LocalPlayer.GameState.combatPhase.State != PhaseState.ACTIVE)
			{
				Deselect();
			}
		}

		private void InputCancel(InputAction.CallbackContext context)
		{
			Deselect();
		}

		private void AddCursor(BuildingOnIsland buildingOnIsland)
		{
			Building? building = buildingOnIsland.island.grid.GetBuilding(buildingOnIsland.buildingId);
			if (!building.HasValue)
			{
				Debug.LogError("Cannot add cursor to unknown building.");
				return;
			}
			TileCursor cursor = Pool.Allocate(tileCursorPrefab, cursorsHolder);
			cursor.Color = cursorColor;
			cursor.SetTiles(building.Value.type.localPositions);
			building.Value.transform.Apply(cursor.transform, buildingOnIsland.island.grid.transform);
			cursors[buildingOnIsland] = cursor;
		}

		private void RemoveCursor(BuildingOnIsland buildingOnIsland)
		{
			if (!cursors.TryGetValue(buildingOnIsland, out TileCursor cursor))
			{
				return;
			}
			cursor.Reset();
			Pool.Free(cursor);
			cursors.Remove(buildingOnIsland);
		}
	}
}
