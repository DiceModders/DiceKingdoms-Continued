using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Technology Limits 1.0.0 (org.dicemodders.dicekingdoms.techlimits), lock-step identical to the mod's
	/// Pairs.cs: the host keeps pairs of a base building and a technology in ONE hidden Text lobby rule <c>techlimits.pairs</c>,
	/// <c>&lt;building&gt;.&lt;technology&gt;=&lt;before&gt;,&lt;after&gt;</c> entries joined with ';', keys sorted ordinal, limits 0..999 (0 = no limit).
	/// On an island each pair gives its "after" limit when the island's player has learnt the technology (compared by NAME), else its "before"
	/// limit; the stricter (smallest non-zero) of them is the island source's limit, combined by <see cref="ModBuildingLimits.LimitOn"/>
	/// (stricter wins) with the building limits. A building with at least one pair is OWNED by Technology limits: its Building limits value /
	/// suggested limit is not used, its Building limits row is locked ("Set by Technology limits").
	/// The rule is frozen at match start like every rule; one member without the mod (same version) makes it "" for everybody.
	/// </summary>
	public static class TechLimitsFeature
	{
		public const string RuleKey = "techlimits.pairs";
		public const int MaxLimit = 999;
		public const int MaxPairs = 64;
		/// <summary>The island source's owner name (ModCore: AddIslandLimits("Technology limits", ...)).</summary>
		public const string SourceName = "Technology limits";

		/// <summary>One pair: a base building, a technology, the limit per island before the technology is learnt and after (0 = no limit).</summary>
		public sealed class Pair
		{
			public int Building;
			public int Technology;
			public int Before;
			public int After;
			public string Key => KeyOf(Building, Technology);
		}

		private static LobbyRule<string> rule;
		private static SortedDictionary<string, Pair> values = new SortedDictionary<string, Pair>(StringComparer.Ordinal);
		private static Dictionary<int, Pair[]> byBuilding = new Dictionary<int, Pair[]>();
		private static bool installed;

		/// <summary>Raised on every computer when the host's pairs change (also after a match starts or ends) or the switch changes.</summary>
		public static event Action Changed;

		public static LobbyRule<string> Rule => rule;

		/// <summary>The feature's switch ([General] Enabled).</summary>
		public static bool On => ModFeatures.TechLimits.IsOn;

		public static bool Editable => rule != null && rule.Editable;

		public static int Count => values.Count;

		public static IEnumerable<Pair> All => values.Values;

		internal static string T(string key, params object[] args) => BuiltInTexts.T(BuiltInMods.TechLimits, key, args);

		public static string KeyOf(int building, int technology) =>
			building.ToString(CultureInfo.InvariantCulture) + "." + technology.ToString(CultureInfo.InvariantCulture);

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.TechLimits, "techlimits");
			MergeOwnTexts();
			// Plugin.cs / Pairs.Install: Text(RuleKey, "Technology limits", "", null, () => false), affects the simulation
			rule = LobbyRules.Text(BuiltInMods.TechLimits, RuleKey, "Technology limits", string.Empty, null, () => false);
			rule.Changed += _ => Load();
			Load();
			ModBuildingLimits.AddIslandLimits(SourceName, LimitOn, Owns, () => BuiltInTexts.T(BuiltInMods.BuildingLimits, "locked.techlimits"));
			ModFeatures.TechLimits.Changed += _ =>
			{
				ModBuildingLimits.RaiseChanged();
				ModEvents.Raise(Changed, "technology limits changed");
			};
			ModFeatures.TechLimits.MarkAvailable();
		}

		// the rebuild's own text (the mod's switch is a config line, here it is in the settings), merged into the mod's set
		private static void MergeOwnTexts()
		{
			TextSet own = ModTexts.Of(BuiltInMods.TechLimits);
			if (own == null) return;
			own.Merge(TextSet.Parse(@"{
  ""switchOff"": { ""en"": ""Technology limits is switched off on this computer (Settings > Game): its limits are not used."", ""de"": ""Technologie-Limits ist auf diesem Computer ausgeschaltet (Einstellungen > Spiel): die Limits gelten nicht."", ""fr"": ""Limites par technologie est désactivé sur cet ordinateur (Paramètres > Jeu) : ses limites ne s'appliquent pas."", ""ru"": ""Лимиты по технологиям выключены на этом компьютере (Настройки > Игра): лимиты не действуют."", ""uk"": ""Ліміти за технологіями вимкнено на цьому комп'ютері (Налаштування > Гра): ліміти не діють."", ""zh-CN"": ""本机已关闭科技建筑上限（设置 > 游戏）：上限不生效。"" }
}", null, BuiltInMods.TechLimits.Name + " (rebuild)"));
		}

		public static Pair Get(string key) => key != null && values.TryGetValue(key, out Pair p) ? p : null;

		// ------------------------------------------------------------------ host edits (each writes the whole text; Pairs.Add / SetLimits / Remove / RemoveAll)

		public static bool Add(int building, int technology, int before, int after)
		{
			if (!Editable || values.Count >= MaxPairs) return false;
			SortedDictionary<string, Pair> next = Copy();
			string key = KeyOf(building, technology);
			if (next.ContainsKey(key)) return false;
			next[key] = new Pair { Building = building, Technology = technology, Before = Clamp(before), After = Clamp(after) };
			return rule.TrySet(Encode(next));
		}

		public static bool SetLimits(string key, int before, int after)
		{
			if (!Editable || !values.TryGetValue(key, out Pair p)) return false;
			SortedDictionary<string, Pair> next = Copy();
			next[key] = new Pair { Building = p.Building, Technology = p.Technology, Before = Clamp(before), After = Clamp(after) };
			return rule.TrySet(Encode(next));
		}

		public static bool Remove(string key)
		{
			if (!Editable) return false;
			SortedDictionary<string, Pair> next = Copy();
			return next.Remove(key) && rule.TrySet(Encode(next));
		}

		public static bool RemoveAll() => Editable && rule.TrySet(string.Empty);

		private static int Clamp(int v) => Math.Clamp(v, 0, MaxLimit);

		private static SortedDictionary<string, Pair> Copy() => new SortedDictionary<string, Pair>(values, StringComparer.Ordinal);

		/// <summary>The rule text of a set of pairs (keys already sorted ordinal by the dictionary).</summary>
		public static string Encode(SortedDictionary<string, Pair> pairs)
		{
			StringBuilder sb = new StringBuilder();
			foreach (Pair p in pairs.Values)
			{
				if (sb.Length > 0) sb.Append(';');
				sb.Append(p.Key).Append('=').Append(p.Before.ToString(CultureInfo.InvariantCulture)).Append(',').Append(p.After.ToString(CultureInfo.InvariantCulture));
			}
			return sb.ToString();
		}

		// ------------------------------------------------------------------ reading the rule (Pairs.Load)

		/// <summary>
		/// The mod's reader: split on ';' dropping empty parts; split once at the first '=' (none or at 0: skipped); left exactly two ints split on
		/// '.' (both &gt;= 0), right exactly two ints split on ','; values clamped to 0..999; a repeated key: the last one wins.
		/// </summary>
		public static SortedDictionary<string, Pair> Parse(string text)
		{
			SortedDictionary<string, Pair> map = new SortedDictionary<string, Pair>(StringComparer.Ordinal);
			foreach (string part in (text ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
			{
				int eq = part.IndexOf('=');
				if (eq <= 0) continue;
				string[] ids = part.Substring(0, eq).Split('.');
				string[] limits = part.Substring(eq + 1).Split(',');
				if (ids.Length != 2 || limits.Length != 2) continue;
				if (!Int(ids[0], out int building) || !Int(ids[1], out int technology) || building < 0 || technology < 0) continue;
				if (!Int(limits[0], out int before) || !Int(limits[1], out int after)) continue;
				Pair pair = new Pair { Building = building, Technology = technology, Before = Clamp(before), After = Clamp(after) };
				map[pair.Key] = pair;
			}
			return map;
		}

		private static bool Int(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

		private static void Load()
		{
			values = Parse(rule != null ? rule.Value : string.Empty);
			Dictionary<int, List<Pair>> grouped = new Dictionary<int, List<Pair>>();
			foreach (Pair p in values.Values)
			{
				if (!grouped.TryGetValue(p.Building, out List<Pair> list)) grouped[p.Building] = list = new List<Pair>();
				list.Add(p);
			}
			Dictionary<int, Pair[]> next = new Dictionary<int, Pair[]>();
			foreach (KeyValuePair<int, List<Pair>> g in grouped) next[g.Key] = g.Value.ToArray();
			byBuilding = next;
			ModBuildingLimits.RaiseChanged(); // owned buildings may have changed (Building limits rows, build bar)
			ModEvents.Raise(Changed, "technology limits changed");
		}

		// ------------------------------------------------------------------ the limit on one island (lock-step, every computer at the same step)

		/// <summary>Owned by Technology limits: the switch is on and the building has at least one pair (its Building limits value is not used).</summary>
		public static bool Owns(BuildingTypeName type) => On && byBuilding.ContainsKey((int)type);

		/// <summary>The stricter (smallest non-zero) limit of the pairs of <paramref name="type"/> (a base building) on <paramref name="island"/>; 0 = none.</summary>
		public static int LimitOn(Island island, BuildingTypeName type)
		{
			if (!On || island == null || !byBuilding.TryGetValue((int)type, out Pair[] pairs)) return 0;
			IList<Technology> learnt = island.statistics != null ? island.statistics.LearntTechnologies : null;
			return LimitFrom(pairs, learnt);
		}

		/// <summary>The pairs' limit for one island's learnt technologies (the check calls this with made-up lists).</summary>
		public static int LimitFrom(Pair[] pairs, IList<Technology> learnt)
		{
			int limit = 0;
			for (int i = 0; i < pairs.Length; i++)
			{
				Pair p = pairs[i];
				int value = Learnt(learnt, p.Technology) ? p.After : p.Before;
				if (value > 0 && (limit <= 0 || value < limit)) limit = value;
			}
			return limit;
		}

		/// <summary>The island's learnt list has a technology of this NAME (not the object: a civilization's own technology list counts too).</summary>
		public static bool Learnt(IList<Technology> list, int technology)
		{
			if (list == null) return false;
			int n = list.Count;
			for (int i = 0; i < n; i++)
			{
				Technology t = list[i];
				if (t != null && (int)t.name == technology) return true;
			}
			return false;
		}

		/// <summary>The pairs of a base building now (the check), or null.</summary>
		public static Pair[] PairsOf(BuildingTypeName type) => byBuilding.TryGetValue((int)type, out Pair[] p) ? p : null;
	}
}
