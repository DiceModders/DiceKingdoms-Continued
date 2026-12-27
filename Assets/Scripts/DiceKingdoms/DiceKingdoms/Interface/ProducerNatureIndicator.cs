using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// Nature producer (lumber camp, quarry, fishing ship) being placed/selected: neighbouring tiles with its nature (gain
	// colour), every other tile of that nature on the island (information blue), yield tooltip while placing.
	public class ProducerNatureIndicator : BuildingIndicator
	{
		private static readonly Vector3 CURSOR_OFFSET = new Vector3(0.5f, 0f, 0f);

		[SerializeField]
		private TileCursor tileCursorPotential;

		[SerializeField]
		private TileCursor tileCursorAffected;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private ToolTip toolTip;

		// Rebuild: reused collections; recomputed only when the selection or the island grid changed.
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
			if (selected.HasValue && selected.GetValueOrDefault().BuildingType is BuildingTypeProducerNature producer && selected.GetValueOrDefault().Island != null)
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
				Building building = new Building { type = producer, transform = s.Transform };
				ResourceAmount yield = producer.Yield(island, building);
				NatureTile nature = producer.NatureTile;
				foreach (int2 tile in grid.NeighborTiles(building))
				{
					NatureTile? tileNature = grid.GetNature(tile);
					if (tileNature.HasValue && tileNature.GetValueOrDefault() == nature)
					{
						affected.Add(tile);
					}
				}
				int2[] affectedTiles = new int2[affected.Count];
				affected.CopyTo(affectedTiles);
				tileCursorAffected.SetTiles(affectedTiles);
				tileCursorAffected.transform.position = grid.transform.position + CURSOR_OFFSET;
				potential.Clear();
				foreach (int2 tile in grid.Positions)
				{
					NatureTile? tileNature = grid.GetNature(tile);
					if (tileNature.HasValue && tileNature.GetValueOrDefault() == nature && !affected.Contains(tile))
					{
						potential.Add(tile);
					}
				}
				tileCursorPotential.SetTiles(potential.ToArray());
				tileCursorPotential.transform.position = grid.transform.position + CURSOR_OFFSET;
				if (s.Placing)
				{
					toolTip.gameObject.SetActive(true);
					toolTip.Text = yield.Total < 1
						? new StructuredText($"{colorPalette.LossColor}0 {producer.YieldResource}{ITextElement.IStyle.IColor.End.INSTANCE}")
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
	}
}
