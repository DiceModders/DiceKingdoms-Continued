using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in LobbyRules 1.0.0: the island grid / land size rules (<see cref="IslandRules"/>), the edited unit and building
	/// values (one hidden Text rule <c>lobbyrules.values</c> applied through <see cref="ModUnitStats"/> and <see cref="ModBalance"/> behind the
	/// <c>lobbyrules.units</c> / <c>lobbyrules.balance</c> gates, priority 0) and the A* step limit of big grids. Lock-step identical to the mod,
	/// so its tags are published (registering the rules publishes them).
	/// <para>Values text (GameValues.cs:13-17,58-71): <c>k=v;k=v</c>, keys sorted ordinal, ints invariant, only changed values:
	/// <c>u.&lt;civ&gt;.&lt;unit&gt;.&lt;Stat&gt;</c> (civ -1 = all, else the HOST's civilization number), <c>b.&lt;building&gt;.&lt;Field&gt;</c>
	/// (Health, TowerRange, TowerPeriod or a resource = cost), <c>t.&lt;technology&gt;.&lt;Resource&gt;</c> (cost).</para>
	/// </summary>
	public static class LobbyRulesFeature
	{
		public static readonly string[] UnitStatNames = { "AttackPeriod", "AttackDelay", "AggroDistance", "Range", "Parry", "BlockArrow", "MissChance" };
		public static readonly string[] ResourceNames = { "Food", "Wood", "Stone", "Gold", "Hammer", "Culture", "Military", "Disaster" };

		/// <summary>Above this the host is asked first (121 .. 201 need the iterative fills, which the rebuild always has).</summary>
		public const int NormalMaxGrid = 119;

		public const int MaxGrid = 201;

		private static readonly SortedDictionary<string, int> values = new SortedDictionary<string, int>(StringComparer.Ordinal);
		private static UnitStatsLayer units;
		private static BalanceLayer balance;
		private static bool installed;
		private static bool extendedOk;
		private static bool asking;

		public static KnownRules.LobbyRulesSet Rules { get; private set; }

		/// <summary>The host's values changed (also when a match starts or ends): screens redraw.</summary>
		public static event Action ValuesChanged;

		public static bool Editable => Rules != null && Rules.Values.Editable;

		public static int Count => values.Count;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.LobbyRules, "lobbyrules");
			Rules = KnownRules.RegisterLobbyRules();
			Rules.Units.Rule.OwnWindow = Rules.Balance.Rule.OwnWindow = true; // their ticks are in the Game values window
			units = ModUnitStats.Register(Rules.Units, 0);
			balance = ModBalance.Register(Rules.Balance, 0);
			Rules.Values.Changed += _ => Load();
			Rules.IslandGrid.Changed += OnGridChanged;
			Load();
			IslandRules.Install();
			ModFeatures.LobbyRules.MarkAvailable();
		}

		// ------------------------------------------------------------------ values

		public static int? Get(string key) => values.TryGetValue(key, out int v) ? v : (int?)null;

		/// <summary>Host: sets (or with null removes) one value; every player receives it through the lobby.</summary>
		public static bool Set(string key, int? value)
		{
			if (!Editable) return false;
			SortedDictionary<string, int> next = new SortedDictionary<string, int>(values, StringComparer.Ordinal);
			if (value == null) next.Remove(key); else next[key] = value.Value;
			return Rules.Values.TrySet(Encode(next));
		}

		public static bool ResetAll() => Editable && Rules.Values.TrySet(string.Empty);

		private static string Encode(SortedDictionary<string, int> map)
		{
			StringBuilder sb = new StringBuilder(map.Count * 16);
			foreach (KeyValuePair<string, int> kv in map)
			{
				if (sb.Length > 0) sb.Append(';');
				sb.Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
			}
			return sb.ToString();
		}

		private static void Load()
		{
			values.Clear();
			string text = Rules.Values.Value ?? string.Empty;
			foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				int i = part.IndexOf('=');
				if (i > 0 && int.TryParse(part.Substring(i + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
					values[part.Substring(0, i)] = v;
			}
			try { Apply(); }
			catch (Exception e) { Debug.LogError("[Mods] game values: " + e); }
			ModEvents.Raise(ValuesChanged, "LobbyRulesFeature.ValuesChanged");
		}

		/// <summary>The kept values as unit-stat and balance changes (GameValues.Apply).</summary>
		private static void Apply()
		{
			units.ClearAll();
			balance.ClearAll();
			Dictionary<(int civ, int unit), UnitStatChange> unitChanges = new Dictionary<(int, int), UnitStatChange>();
			Dictionary<int, BuildingChange> buildings = new Dictionary<int, BuildingChange>();
			Dictionary<int, ResourceChange> techs = new Dictionary<int, ResourceChange>();
			foreach (KeyValuePair<string, int> kv in values)
			{
				string[] p = kv.Key.Split('.');
				int v = kv.Value;
				if (p[0] == "u" && p.Length == 4 && Int(p[1], out int civ) && Int(p[2], out int unit))
				{
					if (civ >= 0 && (civ = CivilizationTable.Lookup(civ)) < 0) continue; // the host's number -> ours; one we lack is skipped
					if (!unitChanges.TryGetValue((civ, unit), out UnitStatChange c)) unitChanges[(civ, unit)] = c = new UnitStatChange();
					SetUnit(c, p[3], v);
				}
				else if (p[0] == "b" && p.Length == 3 && Int(p[1], out int b))
				{
					if (!buildings.TryGetValue(b, out BuildingChange c)) buildings[b] = c = new BuildingChange();
					switch (p[2])
					{
						case "Health": c.Health = v; break;
						case "TowerRange": c.TowerRange = v; break;
						case "TowerPeriod": c.TowerPeriod = v; break;
						default: SetResource(c.Cost ??= new ResourceChange(), p[2], v); break;
					}
				}
				else if (p[0] == "t" && p.Length == 3 && Int(p[1], out int t))
				{
					if (!techs.TryGetValue(t, out ResourceChange c)) techs[t] = c = new ResourceChange();
					SetResource(c, p[2], v);
				}
			}
			foreach (KeyValuePair<(int civ, int unit), UnitStatChange> kv in unitChanges)
			{
				if (kv.Key.civ < 0) units.Set((Unit.Type)kv.Key.unit, kv.Value);
				else units.Set(kv.Key.civ, (Unit.Type)kv.Key.unit, kv.Value);
			}
			foreach (KeyValuePair<int, BuildingChange> kv in buildings) balance.Set((BuildingTypeName)kv.Key, kv.Value);
			foreach (KeyValuePair<int, ResourceChange> kv in techs) balance.SetCost((TechnologyName)kv.Key, kv.Value);
		}

		private static bool Int(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

		private static void SetUnit(UnitStatChange c, string stat, int v)
		{
			switch (stat)
			{
				case "AttackPeriod": c.AttackPeriod = v; break;
				case "AttackDelay": c.AttackDelay = v; break;
				case "AggroDistance": c.AggroDistance = v; break;
				case "Range": c.Range = v; break;
				case "Parry": c.Parry = new Chance(v, 100); break;
				case "BlockArrow": c.BlockArrow = new Chance(v, 100); break;
				case "MissChance": c.MissChance = new Chance(v, 100); break;
			}
		}

		private static void SetResource(ResourceChange c, string name, int v)
		{
			int i = Array.IndexOf(ResourceNames, name);
			if (i >= 0) c[i] = v;
		}

		// ------------------------------------------------------------------ the game's own values (for the values rows)

		/// <summary>A unit stat before this feature: the game's value, with a mod civilization's own defaults on top (chances in whole percent).</summary>
		public static int UnitBase(UnitStats asset, int civilization, Unit.Type unit, string stat)
		{
			UnitStats.Stats g = asset[unit];
			UnitStatChange own = civilization >= 0 ? ModUnitStats.CivilizationDefaults(civilization, unit) : null;
			switch (stat)
			{
				case "AttackPeriod": return own?.AttackPeriod ?? g.attackPeriod;
				case "AttackDelay": return own?.AttackDelay ?? g.attackDelay;
				case "AggroDistance": return own?.AggroDistance ?? g.agroDistance;
				case "Range": return own?.Range ?? (g.rangedOpt.hasValue ? g.rangedOpt.value.range : 0);
				case "Parry": return (own?.Parry ?? ModUnitStats.ChanceOf(g.parryChance)).Percent;
				case "BlockArrow": return (own?.BlockArrow ?? ModUnitStats.ChanceOf(g.blockArrowChance)).Percent;
				case "MissChance": return (own?.MissChance ?? (g.rangedOpt.hasValue ? ModUnitStats.ChanceOf(g.rangedOpt.value.missChance) : default)).Percent;
				default: return 0;
			}
		}

		// ------------------------------------------------------------------ the 121 .. 201 warning

		/// <summary>
		/// The host stepped past the normal range: the game's confirm dialog asks once per game session; Cancel puts the grid back to 119 (no dialog
		/// on this screen: 119 as well). Others only see the value change.
		/// </summary>
		private static void OnGridChanged(int value)
		{
			if (value <= NormalMaxGrid || extendedOk || asking || !Rules.IslandGrid.Editable) return;
			ConfirmModal modal = UnityEngine.Object.FindFirstObjectByType<ConfirmModal>(FindObjectsInactive.Include);
			string text = $"Island grid {value} is in the experimental range ({NormalMaxGrid + 2} .. {MaxGrid}).\n\n" +
			              "Expect a long freeze while the islands are built and slower computer turns, and every player's PC needs to keep up. Use it?";
			if (modal == null)
			{
				DevLog.Info($"[Mods] island grid {value} needs the warning dialog, which is not available here: set to {NormalMaxGrid}.");
				Rules.IslandGrid.TrySet(NormalMaxGrid);
				return;
			}
			asking = true;
			modal.OpenConfirm(ModRows.Raw("!"), ModRows.Raw(text),
				() => { asking = false; Rules.IslandGrid.TrySet(NormalMaxGrid); },
				() => { asking = false; extendedOk = true; }, null);
		}

		internal static void MatchEnded() => asking = false; // the dialog may have closed with the scene, without a callback
	}
}
