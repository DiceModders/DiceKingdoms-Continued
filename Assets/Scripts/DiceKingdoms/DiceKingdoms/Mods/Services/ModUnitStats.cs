using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>A chance as the game stores it: numerator / denominator (ModCore <c>Chance</c>).</summary>
	public readonly struct Chance : IEquatable<Chance>
	{
		public readonly int Numerator;
		public readonly int Denominator;

		public Chance(int numerator, int denominator)
		{
			Numerator = numerator;
			Denominator = denominator;
		}

		public bool Equals(Chance other) => Numerator == other.Numerator && Denominator == other.Denominator;

		public override bool Equals(object obj) => obj is Chance other && Equals(other);

		public override int GetHashCode() => Numerator * 397 ^ Denominator;

		/// <summary>Whole percent (rounded, 0 for 0/0), as the LobbyRules values window shows it.</summary>
		public int Percent => Denominator == 0 ? 0 : (int)Math.Round(100.0 * Numerator / Denominator);
	}

	/// <summary>What a unit-stat layer changes on one unit type; null keeps the value below (ModCore <c>UnitStatChange</c>).</summary>
	public sealed class UnitStatChange
	{
		public int? AttackPeriod, AttackDelay, AggroDistance, Range;
		public Chance? Parry, BlockArrow, MissChance;
	}

	/// <summary>One mod's unit-stat changes behind its "rule on AND every member has the tag" gate (ModCore <c>UnitStatsMod</c>).</summary>
	public sealed class UnitStatsLayer
	{
		internal readonly Dictionary<(int civ, int type), UnitStatChange> Changes = new Dictionary<(int, int), UnitStatChange>();

		internal UnitStatsLayer(EveryoneHasGate gate, int priority)
		{
			Gate = gate;
			Priority = priority;
		}

		public EveryoneHasGate Gate { get; }

		/// <summary>The gate rule's key (ties of equal priority are ordered by it, ordinal).</summary>
		public string Key => Gate.Rule.Key;

		public int Priority { get; }

		/// <summary>A change for every civilization (-1).</summary>
		public UnitStatsLayer Set(Unit.Type unit, UnitStatChange change) => Put(-1, unit, change);

		/// <summary>A change for one civilization (built-in 0..4 or a mod civilization's local number); applied after every all-civilization change.</summary>
		public UnitStatsLayer Set(int civilization, Unit.Type unit, UnitStatChange change)
		{
			if (civilization < 0) throw new ArgumentOutOfRangeException(nameof(civilization));
			return Put(civilization, unit, change);
		}

		public UnitStatsLayer ClearAll() => ModUnitStats.Later(this, () => Changes.Clear());

		private UnitStatsLayer Put(int civilization, Unit.Type unit, UnitStatChange change)
		{
			if (change == null) throw new ArgumentNullException(nameof(change));
			return ModUnitStats.Later(this, () => Changes[(civilization, (int)unit)] = change);
		}
	}

	/// <summary>
	/// Unit combat values layered by mods, lock-step identical to ModCore 1.3.1 <c>UnitStatsApi</c>:
	/// the game's <c>UnitStats.Stats</c>, then a mod civilization's own defaults, then every ACTIVE layer's all-civilization change, then every active
	/// layer's change for the unit's civilization; layers sorted by priority ascending (higher wins), equal priorities by key (ordinal).
	/// Clamps: attack period &gt;= 1, attack delay &gt;= 0, aggro distance &gt;= 0, range &gt;= 1 (ranged units only); chances are written raw.
	/// <para>The original game reads <c>UnitStats[type]</c> only in <c>CombatGrid.NewUnit</c> (3 overloads) and on the Rules screen,
	/// and ModCore's per-civilization context is the new unit's owner (else its deployment's owner). The rebuild asks
	/// here at exactly those places; with no layer and no civilization defaults the game's own object is returned (nothing changes).</para>
	/// A change made during a match waits for its end, as ModCore. Lookups allocate only when a combination is built the first time.
	/// </summary>
	public static class ModUnitStats
	{
		private static readonly List<UnitStatsLayer> layers = new List<UnitStatsLayer>();
		private static readonly Dictionary<(int civ, int type), UnitStatChange> civDefaults = new Dictionary<(int, int), UnitStatChange>();
		private static readonly Dictionary<(UnitStats.Stats original, int civ), UnitStats.Stats> built = new Dictionary<(UnitStats.Stats, int), UnitStats.Stats>();
		private static readonly List<UnitStatsLayer> active = new List<UnitStatsLayer>();
		private static readonly List<UnitStatChange> stack = new List<UnitStatChange>();
		private static readonly List<Action> pending = new List<Action>();
		private static readonly Comparison<UnitStatsLayer> compare = Compare;
		private static ulong builtMask = ulong.MaxValue;
		private static bool subscribed;

		public static IReadOnlyList<UnitStatsLayer> Layers => layers;

		/// <summary>A layer behind an existing gate (e.g. <see cref="KnownRules.LobbyRulesSet.Units"/>). Registering the same gate twice returns the first layer.</summary>
		public static UnitStatsLayer Register(EveryoneHasGate gate, int priority = 0)
		{
			if (gate == null) throw new ArgumentNullException(nameof(gate));
			for (int i = 0; i < layers.Count; i++)
				if (layers[i].Gate == gate) return layers[i];
			if (layers.Count >= 63) throw new InvalidOperationException("At most 63 unit-stat layers.");
			UnitStatsLayer layer = new UnitStatsLayer(gate, priority);
			layers.Add(layer);
			if (!subscribed)
			{
				subscribed = true;
				ModMatch.Ended += ApplyPending;
				ModMatch.Reset += ApplyPending;
			}
			Changed();
			return layer;
		}

		/// <summary>A mod civilization's own values for one of its unit types (part of the civilization; no switch). Null removes them.</summary>
		public static void SetCivilizationDefaults(int civilization, Unit.Type unit, UnitStatChange values)
		{
			if (values == null) civDefaults.Remove((civilization, (int)unit));
			else civDefaults[(civilization, (int)unit)] = values;
			Changed();
		}

		public static UnitStatChange CivilizationDefaults(int civilization, Unit.Type unit) =>
			civDefaults.TryGetValue((civilization, (int)unit), out UnitStatChange v) ? v : null;

		/// <summary>The stats a new unit of <paramref name="owner"/> (else <paramref name="deployment"/>'s owner) gets: ModCore's CombatGrid.NewUnit context.</summary>
		public static UnitStats.Stats ForNewUnit(UnitStats asset, Unit.Type type, Player owner, Deployment deployment)
		{
			UnitStats.Stats original = asset[type];
			if (layers.Count == 0 && civDefaults.Count == 0) return original;
			Player who = owner != null ? owner : deployment?.Owner;
			PlayerSkins skins = who != null ? who.Skins : null;
			return Resolve(original, type, skins != null ? (int)skins.Civilization : -1);
		}

		/// <summary>The game's stats with the layers in force now for a civilization (-1 = unknown: only all-civilization changes).</summary>
		public static UnitStats.Stats Resolve(UnitStats.Stats original, Unit.Type type, int civilization)
		{
			if (original == null || layers.Count == 0 && civDefaults.Count == 0) return original;
			ulong mask = 0;
			for (int i = 0; i < layers.Count; i++)
				if (layers[i].Gate.Active) mask |= 1UL << i;
			if (mask != builtMask)
			{
				built.Clear();
				builtMask = mask;
			}
			if (built.TryGetValue((original, civilization), out UnitStats.Stats done)) return done ?? original;

			active.Clear();
			for (int i = 0; i < layers.Count; i++)
				if ((mask & (1UL << i)) != 0) active.Add(layers[i]);
			active.Sort(compare);
			stack.Clear();
			int t = (int)type;
			if (civilization >= 0 && civDefaults.TryGetValue((civilization, t), out UnitStatChange own)) stack.Add(own);
			for (int i = 0; i < active.Count; i++)
				if (active[i].Changes.TryGetValue((-1, t), out UnitStatChange c)) stack.Add(c);
			if (civilization >= 0)
				for (int i = 0; i < active.Count; i++)
					if (active[i].Changes.TryGetValue((civilization, t), out UnitStatChange c)) stack.Add(c);
			if (stack.Count == 0)
			{
				built[(original, civilization)] = null;
				return original;
			}

			UnitStats.Stats copy = new UnitStats.Stats
			{
				attackPeriod = original.attackPeriod,
				attackDelay = original.attackDelay,
				agroDistance = original.agroDistance,
				parryChance = original.parryChance,
				blockArrowChance = original.blockArrowChance,
				rangedOpt = original.rangedOpt,
				killRewardPool = original.killRewardPool,
				lore = original.lore
			};
			bool ranged = copy.rangedOpt.hasValue;
			for (int i = 0; i < stack.Count; i++)
			{
				UnitStatChange c = stack[i];
				if (c.AttackPeriod is int ap) copy.attackPeriod = Math.Max(1, ap);
				if (c.AttackDelay is int ad) copy.attackDelay = Math.Max(0, ad);
				if (c.AggroDistance is int ag) copy.agroDistance = Math.Max(0, ag);
				if (c.Parry is Chance p) copy.parryChance = Rational(p);
				if (c.BlockArrow is Chance b) copy.blockArrowChance = Rational(b);
				if (ranged && c.Range is int r) copy.rangedOpt.value.range = Math.Max(1, r);
				if (ranged && c.MissChance is Chance m) copy.rangedOpt.value.missChance = Rational(m);
			}
			built[(original, civilization)] = copy;
			return copy;
		}

		public static Chance ChanceOf(UnitStats.Rational r) => new Chance(r.numerator, r.denominator);

		private static UnitStats.Rational Rational(Chance c) => new UnitStats.Rational { numerator = c.Numerator, denominator = c.Denominator };

		private static int Compare(UnitStatsLayer a, UnitStatsLayer b) =>
			a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : string.CompareOrdinal(a.Key, b.Key);

		internal static UnitStatsLayer Later(UnitStatsLayer layer, Action change)
		{
			// every player simulates the match with these values: a change made during it waits for its end
			if (ModLobby.MatchRunning)
			{
				pending.Add(change);
				return layer;
			}
			change();
			Changed();
			return layer;
		}

		private static void Changed()
		{
			built.Clear();
			builtMask = ulong.MaxValue; // never a real mask (at most 63 layers): rebuilt on the next lookup
		}

		private static void ApplyPending()
		{
			if (pending.Count == 0 || ModLobby.MatchRunning) return;
			for (int i = 0; i < pending.Count; i++)
			{
				try { pending[i](); }
				catch (Exception e) { Debug.LogError("[Mods] unit stats: deferred change failed: " + e); }
			}
			pending.Clear();
			Changed();
		}
	}
}
