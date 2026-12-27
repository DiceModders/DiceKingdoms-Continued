using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// Amplifier (windmill, cathedral) being placed/selected: amplified neighbours (gain colour), the other amplified
	// buildings of the island (information blue), and while placing a yield tooltip at the pointer.
	public class ProducerAmplifierIndicator : BuildingIndicator
	{
		// Cursor offset used by the original for both cursors of this indicator.
		private static readonly Vector3 CURSOR_OFFSET = new Vector3(0.5f, 0f, 0f);

		[SerializeField]
		private TileCursor tileCursorPotential;

		[SerializeField]
		private TileCursor tileCursorAffected;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private ToolTip toolTip;

		// Rebuild: reused sets/lists; recomputed only when the selection or the island grid changed.
		private readonly HashSet<int2> affected = new HashSet<int2>();

		private readonly List<int2> potential = new List<int2>();

		private Selected? lastSelected;

		private int lastVersion = -1;

		protected void Update()
		{
			if (!toolTip.isActiveAndEnabled)
			{
				return;
			}
			SetToolTipPosition();
		}

		private void SetToolTipPosition()
		{
			Mouse mouse = Mouse.current;
			if (mouse == null)
			{
				return;
			}
			float2 pointer = mouse.position.ReadValue();
			toolTip.SetScreenPosition(new float2(math.round(pointer.x), math.round(pointer.y) + 16f));
		}

		protected override void OnSelectedChange(Selected? selected)
		{
			if (selected.HasValue && selected.GetValueOrDefault().BuildingType is BuildingTypeProducerAmplifier amplifier && selected.GetValueOrDefault().Island != null)
			{
				Selected s = selected.GetValueOrDefault();
				Island island = s.Island;
				IslandGrid grid = island.grid;
				if (SameSelected(lastSelected, selected) && lastVersion == grid.changeVersion)
				{
					return;
				}
				lastSelected = selected;
				lastVersion = grid.changeVersion;
				tileCursorPotential.Color = colorPalette.InformationBlueColor;
				tileCursorAffected.Color = colorPalette.GainColor;
				affected.Clear();
				Building building = new Building { type = amplifier, transform = s.Transform };
				ResourceAmount yield = amplifier.Yield(island, building);
				BuildingType amplified = amplifier.AmplifiedBuildingType;
				foreach (Building neighbor in grid.Neighbors(building))
				{
					if (neighbor.type == amplified)
					{
						AddPositions(neighbor, affected);
					}
				}
				int2[] affectedTiles = new int2[affected.Count];
				affected.CopyTo(affectedTiles);
				tileCursorAffected.SetTiles(affectedTiles);
				tileCursorAffected.transform.position = grid.transform.position + CURSOR_OFFSET;
				potential.Clear();
				foreach (Building other in grid.Buildings)
				{
					if (other.type == amplified && !affected.Contains(other.transform.position))
					{
						int2[] local = other.type.localPositions;
						for (int i = 0; i < local.Length; i++)
						{
							potential.Add(other.transform.Transform(local[i]));
						}
					}
				}
				tileCursorPotential.SetTiles(potential.ToArray());
				tileCursorPotential.transform.position = grid.transform.position + CURSOR_OFFSET;
				if (s.Placing)
				{
					toolTip.gameObject.SetActive(true);
					toolTip.Text = yield.Total < 1
						? new StructuredText($"{colorPalette.LossColor}0 {amplifier.YieldResource}{ITextElement.IStyle.IColor.End.INSTANCE}")
						: new StructuredText($"{yield}");
					if (toolTip.isActiveAndEnabled)
					{
						SetToolTipPosition();
					}
				}
				else
				{
					toolTip.gameObject.SetActive(false);
				}
				return;
			}
			lastSelected = null;
			lastVersion = -1;
			tileCursorPotential.SetTiles(Array.Empty<int2>());
			tileCursorAffected.SetTiles(Array.Empty<int2>());
			toolTip.gameObject.SetActive(false);
		}

		private static void AddPositions(Building building, HashSet<int2> set)
		{
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				set.Add(building.transform.Transform(local[i]));
			}
		}
	}
}
