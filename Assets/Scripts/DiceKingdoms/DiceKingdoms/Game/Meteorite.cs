using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Castle protection. RNG: roll = NextInt(meteoriteTilesToFullyAllowHitCastle) once, then GetRandomGrass draws:
	// a pick is kept when it covers no Castle tile within the radius, or when roll < scorched (METEORITE ground count
	// before the hit) and it covers at least minimumCastleTiles of them; after 256 rejected picks the last one is used.
	// No grass: nothing happens. The meteor falls 3 s; the crater (radius) is applied 3200 ms after the log.
	[Serializable]
	public class Meteorite : Disaster
	{
		[SerializeField]
		[Header("Visual")]
		private MeteoriteVisual visual;

		[Header("Constants")]
		[SerializeField]
		private int radius;

		[SerializeField]
		private int minimumCastleTiles;

		[SerializeField]
		private int meteoriteTilesToFullyAllowHitCastle;

		private const float FALL_DURATION = 3f;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			int scorched = grid.CountGround(GroundTile.METEORITE);
			// Built-in mods (Cheats meteor rules, lobby rules): T and "any meteor" (castle tiles read 0); the game's values at the default.
			int roll = NextInt(ref random, DiceKingdoms.Mods.CheatsMeteor.HitLimit(meteoriteTilesToFullyAllowHitCastle));
			bool anyMeteor = DiceKingdoms.Mods.CheatsMeteor.CastleCanBeHit;
			int2 impact;
			int rejected = 0;
			while (true)
			{
				int2? pick = grid.GetRandomGrass(ref random);
				if (!pick.HasValue)
				{
					yield break;
				}
				impact = pick.GetValueOrDefault();
				int castleTiles = anyMeteor ? 0 : grid.MeteoriteNumberCastleTiles(impact, radius);
				if (castleTiles < 1 || (roll < scorched && minimumCastleTiles <= castleTiles) || ++rejected > 255)
				{
					break;
				}
			}
			yield return 0;

			HostLog(gameState, "{0} {1} {2}", occurrence.Source, this, occurrence.Target);
			SummaryLog(gameState, occurrence.Target, "{0}", this);
			MeteoriteVisual meteor = SpawnVisual(visual);
			if (meteor != null)
			{
				meteor.Init((float3)TilePoint(grid, impact, 0f), FALL_DURATION);
			}
			yield return 3200;
			grid.MeteoriteDisaster(impact, radius);
			yield return 100;
		}
	}
}
