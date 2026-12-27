using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Modifier-in-range building (lighthouse) being placed/selected: affected buildings in range (gain colour; while
	// placing, buildings already modified are skipped) and the other unmodified buildings of the affected type (blue).
	public class ProducerApplyModifierInRangeIndicator : BuildingIndicator
	{
		private static readonly Vector3 CURSOR_OFFSET = new Vector3(0.5f, 0f, 0f);

		[SerializeField]
		private TileCursor tileCursorPotential;

		[SerializeField]
		private TileCursor tileCursorAffected;

		[SerializeField]
		private ColorPalette colorPalette;

		// Rebuild: reused collections; recomputed only when the selection or the island grid changed.
		private readonly HashSet<int2> affected = new HashSet<int2>();

		private readonly HashSet<Building.Id> alreadyModified = new HashSet<Building.Id>();

		private readonly List<int2> potential = new List<int2>();

		private Selected? lastSelected;

		private int lastVersion = -1;

		protected override void OnSelectedChange(Selected? selected)
		{
			if (selected.HasValue && selected.GetValueOrDefault().BuildingType is BuildingTypeApplyModifierInRange modifierInRange && selected.GetValueOrDefault().Island != null)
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
				alreadyModified.Clear();
				foreach (Building building in grid.Buildings)
				{
					if (BuildingTypeApplyModifierInRange.HasModifier(island, modifierInRange.Modifier, building))
					{
						alreadyModified.Add(building.id);
					}
				}
				Building modifierBuilding = new Building { type = modifierInRange, transform = s.Transform };
				foreach (Building building in grid.Buildings)
				{
					if (s.Placing && alreadyModified.Contains(building.id))
					{
						continue;
					}
					if (modifierInRange.Affects(modifierBuilding, building))
					{
						int2[] local = building.type.localPositions;
						for (int i = 0; i < local.Length; i++)
						{
							affected.Add(building.transform.Transform(local[i]));
						}
					}
				}
				int2[] affectedTiles = new int2[affected.Count];
				affected.CopyTo(affectedTiles);
				tileCursorAffected.SetTiles(affectedTiles);
				tileCursorAffected.transform.position = grid.transform.position + CURSOR_OFFSET;
				potential.Clear();
				BuildingType affectedType = modifierInRange.AffectedBuildingType;
				foreach (Building building in grid.Buildings)
				{
					if (!alreadyModified.Contains(building.id) && building.type == affectedType && !affected.Contains(building.transform.position))
					{
						int2[] local = building.type.localPositions;
						for (int i = 0; i < local.Length; i++)
						{
							potential.Add(building.transform.Transform(local[i]));
						}
					}
				}
				tileCursorPotential.SetTiles(potential.ToArray());
				tileCursorPotential.transform.position = grid.transform.position;
				return;
			}
			lastSelected = null;
			lastVersion = -1;
			tileCursorPotential.SetTiles(Array.Empty<int2>());
			tileCursorAffected.SetTiles(Array.Empty<int2>());
		}
	}
}
