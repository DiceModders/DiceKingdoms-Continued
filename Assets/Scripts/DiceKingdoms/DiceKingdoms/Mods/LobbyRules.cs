using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Every registered lobby rule (ModCore <c>LobbyRuleRegistry</c> + <c>Lobby.Rules</c>), the member-data texts built from them and the
	/// checks that use all of them.
	/// </summary>
	public static class LobbyRules
	{
		public const string RulePrefix = "modcore.rule.";
		public const string DecisionKey = "modcore.decision";
		private const char EntrySep = '\u001e';
		private const char FieldSep = '\u001f';

		private static readonly List<ILobbyRuleInternal> rules = new List<ILobbyRuleInternal>();
		private static readonly Dictionary<string, ILobbyRuleInternal> byKey = new Dictionary<string, ILobbyRuleInternal>(StringComparer.Ordinal);
		private static readonly List<ModIdentity> simulationMods = new List<ModIdentity>();

		/// <summary>Every rule, in registration order.</summary>
		public static IReadOnlyList<ILobbyRule> All => rules;

		/// <summary>Mods that change the simulation (listed in <c>modcore.builds</c>), in the order they were marked.</summary>
		public static IReadOnlyList<ModIdentity> SimulationMods => simulationMods;

		/// <summary>True from the islands spawning until the match ends: every Value is the match value.</summary>
		public static bool Fixed => ModLobby.RulesFrozen;

		/// <summary>Raised when a rule is registered.</summary>
		public static event Action<ILobbyRule> Registered;

		// ------------------------------------------------------------------ registration

		/// <param name="affectsSimulation">False only for purely visual rules (never switched off, never trigger the match guard).</param>
		public static LobbyRule<bool> Toggle(ModIdentity mod, string key, string title, bool defaultValue, string description = null,
			Func<bool> visible = null, bool affectsSimulation = true)
		{
			return Register(mod, key, affectsSimulation, () => new LobbyRule<bool>(mod, LobbyRuleKind.Toggle, key, title, defaultValue, description, visible,
				affectsSimulation, WriteBool, ReadBool));
		}

		/// <summary>An integer clamped to min..max (also the default) and edited in steps.</summary>
		public static LobbyRule<int> Number(ModIdentity mod, string key, string title, int defaultValue, int min, int max, int step,
			string description = null, Func<bool> visible = null, bool affectsSimulation = true)
		{
			if (max < min) (min, max) = (max, min);
			int lo = min, hi = max;
			LobbyRule<int> rule = Register(mod, key, affectsSimulation, () => new LobbyRule<int>(mod, LobbyRuleKind.Number, key, title,
				Math.Clamp(defaultValue, lo, hi), description, visible, affectsSimulation, WriteInt, raw => ReadInt(raw, lo, hi)));
			rule.Min = lo;
			rule.Max = hi;
			rule.Step = Math.Max(1, step);
			return rule;
		}

		/// <summary>One of a few named choices, stored as its index (0 = the first).</summary>
		public static LobbyRule<int> Choice(ModIdentity mod, string key, string title, int defaultIndex, IReadOnlyList<string> choices,
			string description = null, Func<bool> visible = null, bool affectsSimulation = true)
		{
			if (choices == null || choices.Count == 0) throw new ArgumentException("at least one choice is needed", nameof(choices));
			int hi = choices.Count - 1;
			LobbyRule<int> rule = Register(mod, key, affectsSimulation, () => new LobbyRule<int>(mod, LobbyRuleKind.Choice, key, title,
				Math.Clamp(defaultIndex, 0, hi), description, visible, affectsSimulation, WriteInt, raw => ReadInt(raw, 0, hi)));
			rule.Min = 0;
			rule.Max = hi;
			rule.Step = 1;
			rule.SetChoices(new List<string>(choices));
			return rule;
		}

		/// <summary>A text the host sets (synced, frozen and checked like every rule; screens draw no row for it). Steam keeps ~8 KB.</summary>
		public static LobbyRule<string> Text(ModIdentity mod, string key, string title, string defaultValue = "", string description = null,
			Func<bool> visible = null, bool affectsSimulation = true)
		{
			return Register(mod, key, affectsSimulation, () => new LobbyRule<string>(mod, LobbyRuleKind.Text, key, title, defaultValue ?? string.Empty,
				description, visible, affectsSimulation, v => v ?? string.Empty, raw => (true, raw ?? string.Empty)));
		}

		private static LobbyRule<T> Register<T>(ModIdentity mod, string key, bool affectsSimulation, Func<LobbyRule<T>> create)
		{
			if (mod == null) throw new ArgumentNullException(nameof(mod));
			if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A lobby rule needs a key.", nameof(key));
			if (byKey.TryGetValue(key, out ILobbyRuleInternal existing))
			{
				if (existing is LobbyRule<T> same) return same;
				throw new InvalidOperationException($"Lobby rule '{key}' is already registered with another type.");
			}
			LobbyRule<T> rule = create();
			rules.Add(rule);
			byKey[key] = rule;
			if (affectsSimulation) MarkSimulation(mod);
			ModLobby.PublishMods(); // already in a lobby: tell the others about the new key
			ModEvents.Raise(Registered, (ILobbyRule)rule, "LobbyRules.Registered");
			return rule;
		}

		public static ILobbyRule Find(string key) => key != null && byKey.TryGetValue(key, out ILobbyRuleInternal r) ? r : null;

		/// <summary>The mod changes the simulation (a rule, a civilization, a tree, balance...): it is listed in <c>modcore.builds</c>.</summary>
		public static void MarkSimulation(ModIdentity mod)
		{
			if (mod == null || simulationMods.Contains(mod)) return;
			simulationMods.Add(mod);
			ModLobby.PublishMods();
		}

		// ------------------------------------------------------------------ value texts

		private static string WriteBool(bool v) => v ? "1" : "0";

		private static (bool, bool) ReadBool(string raw)
		{
			if (raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return (true, true);
			if (raw == "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return (true, false);
			return (false, false);
		}

		private static string WriteInt(int v) => v.ToString(CultureInfo.InvariantCulture);

		private static (bool, int) ReadInt(string raw, int lo, int hi) =>
			int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? (true, Math.Clamp(v, lo, hi)) : (false, 0);

		// ------------------------------------------------------------------ freeze

		public static void ReevaluateAll()
		{
			// rules are only ever appended: one registered by a handler meanwhile is not visited
			int count = rules.Count;
			for (int i = 0; i < count; i++)
			{
				try { rules[i].Reevaluate(); }
				catch (Exception e) { Debug.LogError("[Mods] lobby rule: " + e); }
			}
		}

		/// <summary>
		/// Fixes every rule for the match. A client uses the host's decision when there is one (the host decided with its own view of the
		/// lobby); without one every computer decides by itself from the same lobby data.
		/// </summary>
		internal static void FreezeAll()
		{
			Dictionary<string, string> decided = ModLobby.IsHost ? null : ReadDecision(ModLobby.GetLobbyData(DecisionKey));
			int used = 0;
			// rules are only ever appended: one registered by a handler meanwhile is not visited
			int count = rules.Count;
			for (int i = 0; i < count; i++)
			{
				ILobbyRuleInternal r = rules[i];
				try
				{
					if (decided != null && decided.TryGetValue(Clean(r.Key), out string raw) && r.FreezeFrom(raw)) used++;
					else r.Freeze();
				}
				catch (Exception e) { Debug.LogError("[Mods] lobby rule: " + e); }
			}
			if (decided != null) DevLog.Info($"[Mods] lobby rules: {used} value(s) taken from the host's decision.");
		}

		internal static void UnfreezeAll()
		{
			// rules are only ever appended: one registered by a handler meanwhile is not visited
			int count = rules.Count;
			for (int i = 0; i < count; i++)
			{
				try { rules[i].Unfreeze(); }
				catch (Exception e) { Debug.LogError("[Mods] lobby rule: " + e); }
			}
		}

		/// <summary>"d1" + per rule of a mod that is on: RS + key + US + frozen value text (RS / US in values become spaces).</summary>
		public static string DescribeDecision()
		{
			StringBuilder sb = new StringBuilder("d1");
			for (int i = 0; i < rules.Count; i++)
			{
				ILobbyRuleInternal r = rules[i];
				if (!ModFeatures.IsOn(r.Mod)) continue; // a mod switched off is announced as missing: clients decide "default" by themselves
				string raw;
				try { raw = r.FrozenRaw; }
				catch (Exception e) { Debug.LogWarning("[Mods] lobby rule '" + r.Key + "': " + e.Message); continue; }
				if (raw == null) continue;
				sb.Append(EntrySep).Append(Clean(r.Key)).Append(FieldSep).Append(raw.Replace(EntrySep, ' ').Replace(FieldSep, ' '));
			}
			return sb.ToString();
		}

		public static Dictionary<string, string> ReadDecision(string data)
		{
			if (string.IsNullOrEmpty(data) || !data.StartsWith("d1", StringComparison.Ordinal)) return null;
			Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (string entry in data.Split(EntrySep))
			{
				int at = entry.IndexOf(FieldSep);
				if (at > 0) map[entry.Substring(0, at)] = entry.Substring(at + 1);
			}
			return map;
		}

		// ------------------------------------------------------------------ modcore.mods

		/// <summary>"v1" + per mod that is on (order of its first rule): ";" + id|name|version|key1,key2,...</summary>
		public static string DescribeMods()
		{
			StringBuilder sb = new StringBuilder("v1");
			List<ModIdentity> order = null;
			for (int i = 0; i < rules.Count; i++)
			{
				ModIdentity mod = rules[i].Mod;
				if (!ModFeatures.IsOn(mod)) continue; // switched off: announced as missing
				order ??= new List<ModIdentity>(4);
				if (!order.Contains(mod)) order.Add(mod);
			}
			if (order == null) return sb.ToString();
			for (int m = 0; m < order.Count; m++)
			{
				ModIdentity mod = order[m];
				sb.Append(';').Append(Clean(mod.Id)).Append('|').Append(Clean(mod.Name)).Append('|').Append(Clean(mod.Version)).Append('|');
				bool first = true;
				for (int i = 0; i < rules.Count; i++)
				{
					if (!rules[i].Mod.Equals(mod)) continue;
					if (!first) sb.Append(',');
					sb.Append(Clean(rules[i].Key));
					first = false;
				}
			}
			return sb.ToString();
		}

		/// <summary>ModCore <c>LobbyRuleRegistry.Clean</c>: ; | , @ become _.</summary>
		public static string Clean(string s) => (s ?? string.Empty).Replace(';', '_').Replace('|', '_').Replace(',', '_').Replace('@', '_');

		/// <summary>"key@version": what a member must have published for this rule.</summary>
		public static string TagOf(ILobbyRule rule) => Clean(rule.Key) + "@" + Clean(rule.Mod.Version);

		/// <summary>Rule tags another member published; null when not "v1" (= has nothing).</summary>
		public static HashSet<string> ParseKeys(string raw)
		{
			if (string.IsNullOrEmpty(raw) || !raw.StartsWith("v1", StringComparison.Ordinal)) return null;
			HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
			string[] parts = raw.Split(';');
			for (int i = 1; i < parts.Length; i++)
			{
				string[] fields = parts[i].Split('|');
				if (fields.Length < 4 || fields[3].Length == 0) continue;
				foreach (string k in fields[3].Split(','))
					keys.Add(k + "@" + fields[2]);
			}
			return keys;
		}

		// ------------------------------------------------------------------ member checks

		/// <summary>The name of the first OTHER lobby member without this rule tag, or null (AI players never count).</summary>
		public static string FirstMissing(ILobbyRule rule)
		{
			if (!ModLobby.InLobby) return null;
			string tag = TagOf(rule);
			IReadOnlyList<LobbyMember> members = ModLobby.Members;
			for (int i = 0; i < members.Count; i++)
				if (!members[i].IsLocal && !ModLobby.MemberHasKey(members[i].SteamId, tag)) return members[i].Name;
			return null;
		}

		/// <summary>Every other member published this rule tag (ModCore <c>BuiltInChanges.EveryoneHas</c>).</summary>
		public static bool EveryoneHas(ILobbyRule rule)
		{
			string tag = TagOf(rule);
			IReadOnlyList<LobbyMember> members = ModLobby.Members;
			for (int i = 0; i < members.Count; i++)
				if (!members[i].IsLocal && !ModLobby.MemberHasKey(members[i].SteamId, tag)) return false;
			return true;
		}

		/// <summary>The first rule this match uses that the member lacks, or null.</summary>
		public static ILobbyRule FirstInUseMissing(ulong steamId)
		{
			for (int i = 0; i < rules.Count; i++)
				if (rules[i].InUse && !ModLobby.MemberHasKey(steamId, TagOf(rules[i]))) return rules[i];
			return null;
		}

		/// <summary>ModCore's warning lines (lobby open only; English, text only).</summary>
		public static List<string> Warnings()
		{
			List<string> lines = new List<string>();
			if (!ModLobby.InLobby || ModLobby.MatchRunning) return lines;
			HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
			IReadOnlyList<LobbyMember> members = ModLobby.Members;
			for (int r = 0; r < rules.Count; r++)
			{
				ILobbyRuleInternal rule = rules[r];
				if (!rule.AffectsSimulation || !rule.IsNonDefault) continue;
				string tag = TagOf(rule);
				for (int i = 0; i < members.Count; i++)
				{
					LobbyMember member = members[i];
					if (member.IsLocal || ModLobby.MemberHasKey(member.SteamId, tag)) continue;
					if (!seen.Add(member.SteamId + "|" + rule.Mod.Id)) continue;
					string other = ModLobby.MemberVersionOf(member.SteamId, Clean(rule.Key));
					lines.Add(other != null
						? $"{member.Name} has {rule.Mod.Name} {other}, the host has {rule.Mod.Version}: this rule will be off for everyone in the match."
						: $"{member.Name} does not have {rule.Mod.Name}, this rule will be off for everyone in the match.");
				}
			}
			// The rebuild's fingerprint is empty, so ModCore's "different build" warning never applies to it.
			return lines;
		}
	}
}
