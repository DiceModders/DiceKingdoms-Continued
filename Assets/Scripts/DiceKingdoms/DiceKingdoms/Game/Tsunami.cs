using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// RNG: only IslandGrid.GetTsunamiImpact (one RandomTile draw). The wave starts startDistance tiles away from the
	// impact on the side away from the grid centre and moves along Ray(start, impact). Its shape = offsets d with
	// r-2 <= |d| < r (squared) facing the travel direction. At each ray step every shape tile that is land or holds a
	// building gets a splash; an INNER_CLIFF tile drops that offset from the shape (swap-back removal), other tiles
	// sink after the step's delay (startToImpactDurationMilliseconds / ray length): TsunamiDisaster each, then the
	// remains models are refreshed.
	[Serializable]
	public class Tsunami : Disaster
	{
		[Header("Constants")]
		[SerializeField]
		private int radius;

		[SerializeField]
		private int startDistance;

		[SerializeField]
		private int startToImpactDurationMilliseconds;

		[Header("References")]
		[SerializeField]
		private TsunamiTileVisual tileVisualPrefab;

		[SerializeField]
		private TsunamiVisual visualPrefab;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			yield return 0;

			HostLog(gameState, "{0} {1} {2}", occurrence.Source, this, occurrence.Target);
			IslandGrid grid = island.grid;
			int2? impactOpt = grid.GetTsunamiImpact(ref random);
			if (!impactOpt.HasValue)
			{
				yield break;
			}
			int2 impact = impactOpt.GetValueOrDefault();
			int2 toCenter = grid.size / 2 - impact;
			int lengthSq = IntMath.LengthSq(toCenter);
			int2 start;
			if (lengthSq == 0)
			{
				start = new int2(impact.x + startDistance, impact.y);
			}
			else
			{
				int length = IntMath.IntSqrt(lengthSq);
				start = new int2(impact.x - toCenter.x * startDistance / length, impact.y - toCenter.y * startDistance / length);
			}

			Vector3 impactPoint = TilePoint(grid, impact, 0f);
			float3 direction = math.normalize(grid.Center - (float3)impactPoint);
			quaternion rotation = quaternion.LookRotation(direction, grid.transform.up);
			SpawnVisual(visualPrefab, impactPoint, rotation);

			List<int2> shape = new List<int2>();
			int2 travel = impact - start;
			int outerSq = IntMath.Sq(radius);
			int innerSq = IntMath.Sq(radius - 2);
			for (int y = -radius; y <= radius; y++)
			{
				for (int x = -radius; x <= radius; x++)
				{
					if (travel.y * y + travel.x * x < 0)
					{
						continue;
					}
					int offsetSq = IntMath.LengthSq(new int2(x, y));
					if (offsetSq < outerSq && innerSq <= offsetSq)
					{
						shape.Add(new int2(x, y));
					}
				}
			}
			List<int2> ray = new List<int2>(IslandGrid.Ray(start, impact));
			List<int2> toSink = new List<int2>();
			for (int r = 0; r < ray.Count; r++)
			{
				int2 position = ray[r];
				for (int index = 0; index < shape.Count; index++)
				{
					int2 tile = position + shape[index];
					GroundTile ground = grid.Ground(tile);
					if (ground.IsWater() && !grid.BuildingAt(tile).HasValue)
					{
						continue;
					}
					SpawnVisual(tileVisualPrefab, TilePoint(grid, tile, ground == GroundTile.INNER_CLIFF ? 2f : 0f), Quaternion.identity);
					if (ground == GroundTile.INNER_CLIFF)
					{
						int last = shape.Count - 1;
						shape[index] = shape[last];
						shape.RemoveAt(last);
						index--;
					}
					else
					{
						toSink.Add(tile);
					}
				}
				yield return startToImpactDurationMilliseconds / ray.Count;
				if (toSink.Count > 0)
				{
					for (int i = 0; i < toSink.Count; i++)
					{
						grid.TsunamiDisaster(toSink[i]);
					}
					grid.UpdateBuildingRemainsVisuals();
					toSink.Clear();
				}
			}
			yield return 0;
		}
	}
}
