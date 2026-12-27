using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Game
{
	// A disaster type (one instance per type in the Disasters asset). Execute is played on every machine for one
	// occurrence: the game changes happen between the yielded delays (ms) and draw only from the given random.
	[Serializable]
	public abstract class Disaster
	{
		public string name;

		public Sprite icon;

		public int affectedOthers;

		public int threshold;

		public bool AffectsOthers => affectedOthers > 0;

		public abstract IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random);

		// Unity.Mathematics.Random step returning the previous state (what NextInt uses inside).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		protected static uint NextState(ref Unity.Mathematics.Random random)
		{
			uint state = random.state;
			uint next = state ^ (state << 13);
			next ^= next >> 17;
			next ^= next << 5;
			random.state = next;
			return state;
		}

		// = Random.NextInt(max) without the debug range check (max may be 0 or negative).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		protected static int NextInt(ref Unity.Mathematics.Random random, int max)
		{
			return (int)((ulong)NextState(ref random) * (ulong)(long)max >> 32);
		}

		// Log line written by the host only (GameState owner), like the original.
		protected static void HostLog(GameState gameState, string format, object a, object b, object c)
		{
			if (gameState.IsOwner)
			{
				gameState.log.AddMessage(FormattableStringFactory.Create(format, a, b, c));
			}
		}

		protected static void HostLog(GameState gameState, string format, object a, object b, object c, object d)
		{
			if (gameState.IsOwner)
			{
				gameState.log.AddMessage(FormattableStringFactory.Create(format, a, b, c, d));
			}
		}

		// Text after the target player's name in the player summaries (every machine).
		protected static void SummaryLog(GameState gameState, Player target, string format, params object[] arguments)
		{
			gameState.onDisasterLog(target, new StructuredText(FormattableStringFactory.Create(format, arguments)));
		}

		// Tile centre of the grid at the given local height, in world space.
		protected static Vector3 TilePoint(IslandGrid grid, int2 tile, float height)
		{
			return grid.transform.TransformPoint(tile.x + 0.5f, height, tile.y + 0.5f);
		}

		// Pooled effect under TempEffects (client visuals; nothing when there is no effect holder or prefab).
		protected static T SpawnVisual<T>(T prefab, Vector3 position, Quaternion rotation) where T : Component
		{
			TempEffects tempEffects = TempEffects.Instance;
			if (tempEffects == null || prefab == null)
			{
				return null;
			}
			return Pool.Allocate(prefab, position, rotation, tempEffects.transform);
		}

		protected static T SpawnVisual<T>(T prefab) where T : Component
		{
			TempEffects tempEffects = TempEffects.Instance;
			if (tempEffects == null || prefab == null)
			{
				return null;
			}
			return Pool.Allocate(prefab, tempEffects.transform);
		}

		// First Castle of the grid in id order.
		protected static Building? FirstCastle(IslandGrid grid)
		{
			foreach (Building building in grid.Buildings)
			{
				if (building.type is BuildingTypeCastle)
				{
					return building;
				}
			}
			return null;
		}
	}
}
