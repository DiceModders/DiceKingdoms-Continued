using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Cheats 1.0.0 meteor rules, understood and published (the local cheats are not built in). Meteor.cs / Patches.cs:
	/// <c>cheats.meteor.castle</c> Choice {Game rule, Any meteor, Never} default 0 and <c>cheats.meteor.limitT</c> Number 0 .. 4096 step 16 default 0.
	/// The meteorite (simulated on every computer) keeps the castle safe unless roll &lt; scorched tiles, with roll = NextInt(T) drawn once per
	/// meteorite and T = <c>Meteorite.meteoriteTilesToFullyAllowHitCastle</c> (game 128):
	/// <list type="bullet">
	/// <item>Game rule: T = limitT when &gt; 0, else the game's value.</item>
	/// <item>Any meteor: T stays the game's, and the castle tile count (IslandGrid.MeteoriteNumberCastleTiles, called only by the meteorite)
	/// reads 0, so the first grass pick is taken.</item>
	/// <item>Never: T = int.MaxValue (the roll is a 64-bit multiply, so any positive int is safe and the RNG use is unchanged).</item>
	/// </list>
	/// Feature switched off: the game's value (and the rules are announced as missing, so everybody falls back to the defaults).
	/// </summary>
	public static class CheatsMeteor
	{
		private static KnownRules.CheatsMeteorSet rules;
		private static bool installed;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.Cheats, "cheats");
			// The mod shows the rows only while its local cheats are unlocked; the rebuild has no local cheats, so the host sees them (group "Cheats").
			rules = KnownRules.RegisterCheatsMeteor(() => true);
			ModFeatures.Cheats.MarkAvailable();
		}

		/// <summary>The T this meteorite uses (Meteor.BeforeExecute).</summary>
		public static int HitLimit(int gameValue)
		{
			if (rules == null || !ModFeatures.Cheats.IsOn) return gameValue;
			int castle = rules.Castle.Value;
			if (castle == KnownRules.MeteorNever) return int.MaxValue;
			if (castle == KnownRules.MeteorAnyMeteor) return gameValue;
			int limit = rules.LimitT.Value;
			return limit > 0 ? limit : gameValue;
		}

		/// <summary>Any meteor may hit the castle: the castle tile count reads 0 (Patches.CastleTiles).</summary>
		public static bool CastleCanBeHit => rules != null && ModFeatures.Cheats.IsOn && rules.Castle.Value == KnownRules.MeteorAnyMeteor;
	}
}
