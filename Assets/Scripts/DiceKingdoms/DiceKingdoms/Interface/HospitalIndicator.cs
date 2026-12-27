using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Hospital being placed/selected: tiles of the neighbouring buildings and of their neighbours that can get sick.
	public class HospitalIndicator : BuildingIndicator
	{
		[SerializeField]
		private TileCursor tileCursor;

		// Rebuild: recomputed only when the selection or the island grid changed (placers call this every frame).
		private readonly HashSet<int2> affected = new HashSet<int2>();

		private Selected? lastSelected;

		private int lastVersion = -1;

		protected override void OnSelectedChange(Selected? selected)
		{
			if (selected.HasValue && selected.GetValueOrDefault().BuildingType is BuildingTypeHospital && selected.GetValueOrDefault().Island != null)
			{
				Selected s = selected.GetValueOrDefault();
				IslandGrid grid = s.Island.grid;
				if (Same(lastSelected, selected) && lastVersion == grid.changeVersion)
				{
					return;
				}
				lastSelected = selected;
				lastVersion = grid.changeVersion;
				affected.Clear();
				Building hospital = new Building { type = s.BuildingType, transform = s.Transform };
				foreach (Building neighbor in grid.Neighbors(hospital))
				{
					AddPositions(grid, neighbor);
					foreach (Building second in grid.Neighbors(neighbor))
					{
						AddPositions(grid, second);
					}
				}
				int2[] tiles = new int2[affected.Count];
				affected.CopyTo(tiles);
				tileCursor.SetTiles(tiles);
				tileCursor.transform.position = grid.transform.position;
				return;
			}
			lastSelected = null;
			lastVersion = -1;
			tileCursor.SetTiles(Array.Empty<int2>());
		}

		private void AddPositions(IslandGrid grid, Building building)
		{
			if (!grid.CanGetSick(building.type))
			{
				return;
			}
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				affected.Add(building.transform.Transform(local[i]));
			}
		}

		private static bool Same(Selected? a, Selected? b)
		{
			if (a.HasValue != b.HasValue)
			{
				return false;
			}
			if (!a.HasValue)
			{
				return true;
			}
			Selected x = a.GetValueOrDefault();
			Selected y = b.GetValueOrDefault();
			return x.Island == y.Island && x.BuildingType == y.BuildingType && x.Transform.Equals(y.Transform) && x.Placing == y.Placing;
		}
	}
}
