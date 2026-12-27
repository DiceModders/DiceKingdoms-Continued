using System;
using System.Collections.Generic;
using DiceKingdoms.Environment;
using DiceKingdoms.Interface;
using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;
using Utility.Collections;

namespace DiceKingdoms.Game
{
	// Like Lightning (same start / blob draws, nbTile tiles) but bolts fall along the BFS: on a tile with wait == 0
	// one NextInt(3) draw sets wait = 1..3 and a bolt falls (250 ms), other tiles count wait down (50 ms). Each tile
	// becomes scorched earth after its delay.
	[Serializable]
	public class Thunderstorm : Disaster
	{
		public int nbTile;

		[Header("Visual")]
		[SerializeField]
		private LightningVisual visualPrefab;

		private DayNightCycle dayNightCycle;

		[CanBeNull]
		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			int2? start = grid.GetRandomStormStartPosition(ref random);
			if (!start.HasValue)
			{
				yield break;
			}
			Tree<int2> blob = grid.RandomFreeBlob(ref random, start.GetValueOrDefault(), nbTile);
			if (blob == null)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} {2}", occurrence.Source, this, occurrence.Target);
			if (dayNightCycle == null)
			{
				dayNightCycle = UnityEngine.Object.FindObjectOfType<DayNightCycle>();
			}
			if (dayNightCycle != null)
			{
				dayNightCycle.Cloudiness = 1f;
				if (dayNightCycle.Cloudiness < Lightning.STORM_CLOUDINESS)
				{
					yield return 500;
				}
			}
			int wait = 0;
			foreach ((Tree<int2> parent, Tree<int2> current) in blob.BFS())
			{
				if (wait == 0)
				{
					wait = NextInt(ref random, 3) + 1;
					SpawnVisual(visualPrefab, TilePoint(grid, current.Value, 0f), Quaternion.identity);
					yield return 250;
				}
				else
				{
					wait--;
					yield return 50;
				}
				grid.StormDisaster(current.Value, Lightning.Connections(parent, current));
			}
			yield return 100;
			if (dayNightCycle != null)
			{
				dayNightCycle.Cloudiness = 0f;
			}
		}
	}
}
