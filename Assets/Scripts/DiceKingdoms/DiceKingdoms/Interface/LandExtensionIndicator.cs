using System;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Land camp being placed/selected: the water tiles it would turn into piers (gain colour).
	public class LandExtensionIndicator : BuildingIndicator
	{
		[SerializeField]
		private TileCursor tileCursorAffected;

		[SerializeField]
		private ColorPalette colorPalette;

		// Rebuild: recomputed only when the selection or the island grid changed.
		private Selected? lastSelected;

		private int lastVersion = -1;

		protected override void OnSelectedChange(Selected? selected)
		{
			if (selected.HasValue && selected.GetValueOrDefault().BuildingType is BuildingTypeLandExtension landExtension && selected.GetValueOrDefault().Island != null)
			{
				Selected s = selected.GetValueOrDefault();
				Island island = s.Island;
				if (SameSelected(lastSelected, selected) && lastVersion == island.grid.changeVersion)
				{
					return;
				}
				lastSelected = selected;
				lastVersion = island.grid.changeVersion;
				tileCursorAffected.Color = colorPalette.GainColor;
				Building building = new Building { type = landExtension, transform = s.Transform };
				tileCursorAffected.SetTiles(landExtension.AffectedPositions(island, building));
				tileCursorAffected.transform.position = island.grid.transform.position;
				return;
			}
			lastSelected = null;
			lastVersion = -1;
			tileCursorAffected.SetTiles(Array.Empty<int2>());
		}
	}
}
