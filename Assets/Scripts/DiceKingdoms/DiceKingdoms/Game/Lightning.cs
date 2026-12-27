using System;
using System.Collections.Generic;
using DiceKingdoms.Environment;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;
using Utility.Collections;

namespace DiceKingdoms.Game
{
	// RNG: one GetRandomStormStartPosition draw, then RandomFreeBlob(start, nbTile). Sky darkens (500 ms wait if it is
	// not dark enough yet), one bolt at the start, then every blob tile in BFS order (10 ms apart) becomes scorched
	// earth joined to its parent and children; sky clears after 100 ms.
	[Serializable]
	public class Lightning : Disaster
	{
		public int nbTile;

		[Header("Visual")]
		[SerializeField]
		private LightningVisual visualPrefab;

		private DayNightCycle dayNightCycle;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			int2? start = grid.GetRandomStormStartPosition(ref random);
			if (!start.HasValue)
			{
				yield break;
			}
			int2 startPosition = start.GetValueOrDefault();
			Tree<int2> blob = grid.RandomFreeBlob(ref random, startPosition, nbTile);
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
				if (dayNightCycle.Cloudiness < STORM_CLOUDINESS)
				{
					yield return 500;
				}
			}
			SpawnVisual(visualPrefab, TilePoint(grid, startPosition, 0f), Quaternion.identity);
			foreach ((Tree<int2> parent, Tree<int2> current) in blob.BFS())
			{
				yield return 10;
				grid.StormDisaster(current.Value, Connections(parent, current));
			}
			yield return 100;
			if (dayNightCycle != null)
			{
				dayNightCycle.Cloudiness = 0f;
			}
		}

		// Cloudiness the storm waits for (original constant 0.9).
		internal const float STORM_CLOUDINESS = 0.9f;

		// Sides (E, N, W, S) of the tile joined to its parent and children in the blob.
		internal static bool4 Connections(Tree<int2> parent, Tree<int2> current)
		{
			bool4 connected = false;
			int2 position = current.Value;
			if (parent != null)
			{
				connected[(int)GridTransform.Orientation.FromDelta(parent.Value - position).value] = true;
			}
			List<Tree<int2>> children = current.Children;
			for (int i = 0; i < children.Count; i++)
			{
				connected[(int)GridTransform.Orientation.FromDelta(children[i].Value - position).value] = true;
			}
			return connected;
		}
	}
}
