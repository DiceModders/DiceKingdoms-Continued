using System;
using System.Collections.Generic;
using System.Text;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in BuildingLimits 1.0.1 (Limits.cs): one Number rule per buildable BASE building type, in the game's Types order,
	/// key <c>limits.&lt;BuildingTypeName name&gt;</c> (a building without an enum name: its number, the Casino <c>limits.24</c>), default = the
	/// suggested limit (else 0), 0 .. 50 x step, step = bulk size (walls count pieces), group "limits". The list is read when the game data has loaded
	/// and again on every lobby change (never while the rules are fixed), so a building feature that adds its type later (the Casino) gets
	/// its rule then. The checking is <see cref="ModBuildingLimits"/>'s (ModCore's); this feature only gives it the numbers.
	/// </summary>
	public static class BuildingLimitsFeature
	{
		private static readonly Dictionary<int, LobbyRule<int>> byType = new Dictionary<int, LobbyRule<int>>();
		private static bool installed;

		/// <summary>The rule of a base building type, or null.</summary>
		public static LobbyRule<int> RuleOf(BuildingTypeName type) => byType.TryGetValue((int)type, out LobbyRule<int> rule) ? rule : null;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.BuildingLimits, "buildinglimits");
			ModBuildingLimits.SetSource(LimitOf);
			ModHost.WhenGameDataLoaded(Scan);
			ModLobby.Changed += Scan;
			ModFeatures.BuildingLimits.MarkAvailable();
		}

		/// <summary>The host's number for a base building in this match; null (the suggested limit) when switched off or without a rule.</summary>
		private static int? LimitOf(BuildingTypeName type)
		{
			if (!ModFeatures.BuildingLimits.IsOn || !byType.TryGetValue((int)type, out LobbyRule<int> rule)) return null;
			return Math.Max(0, rule.Value);
		}

		/// <summary>A rule for every buildable base building of the game's list that has none yet (cheap when nothing is new).</summary>
		public static void Scan()
		{
			try
			{
				if (LobbyRules.Fixed || !ModHost.IsGameDataLoaded) return; // never add rules during a match
				BuildingTypes types = ModBalance.BuildingTypesAsset;
				if (types == null)
				{
					BuildingTypes[] found = Resources.FindObjectsOfTypeAll<BuildingTypes>();
					types = found.Length > 0 ? found[0] : null;
				}
				BuildingType[] list = types != null ? types.Types : null;
				if (list == null) return;
				int before = byType.Count;
				for (int i = 0; i < list.Length; i++) // the game's own order, the build bar's order
				{
					BuildingType type = list[i];
					if (type == null || !type.IsBuildable) continue;
					if (ModBuildingLimits.BaseOf(type.name) != type.name) continue; // an upgraded building counts with its base
					if (byType.ContainsKey((int)type.name)) continue;
					string name = type.name.ToString(); // FARM, GUARD_TOWER ...; a building without an enum name: its number
					LobbyRule<int> rule = KnownRules.RegisterBuildingLimit(name, Pretty(name), ModBuildingLimits.SuggestedLimit(type.name), type.bulkSize);
					// the mod laid the game's own building names over its titles (Limits.GameNames, again on a language change); the Casino's
					// "building.24.name" answers through its gamekey: text
					string key = "building." + name + ".name";
					rule.TitleSource = () => ModTexts.Game(key, string.Empty); // empty (no game text): the English title above
					// a building Technology limits owns (at least one pair): this value is not used, its row is locked with the reason
					BuildingTypeName owned = type.name;
					rule.LockSource = () => ModBuildingLimits.LockedTextOf(owned);
					byType[(int)type.name] = rule;
				}
				if (byType.Count != before) DevLog.Info($"[Mods] building limits: {byType.Count} kinds of building ({byType.Count - before} new).");
			}
			catch (Exception e) { Debug.LogError("[Mods] building limits (building list): " + e); }
		}

		/// <summary>"GUARD_TOWER" -> "Guard Tower"; a number -> "Building 24".</summary>
		private static string Pretty(string name)
		{
			if (name == ((int)CasinoType.Name).ToString()) return "Casino";
			if (name.Length > 0 && char.IsDigit(name[0])) return "Building " + name;
			StringBuilder sb = new StringBuilder(name.Length);
			foreach (string word in name.Split('_', StringSplitOptions.RemoveEmptyEntries))
			{
				if (sb.Length > 0) sb.Append(' ');
				sb.Append(char.ToUpperInvariant(word[0])).Append(word.Substring(1).ToLowerInvariant());
			}
			return sb.ToString();
		}
	}
}
