using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using SteamLobby = Steamworks.Data.Lobby;

namespace DiceKingdoms.Mods
{
	/// <summary>One human member of the Steam lobby (AI players are not Steam members).</summary>
	public readonly struct LobbyMember
	{
		public readonly ulong SteamId;
		public readonly string Name;
		/// <summary>The Steam lobby owner (ModCore's host).</summary>
		public readonly bool IsHost;
		public readonly bool IsLocal;

		public LobbyMember(ulong steamId, string name, bool isHost, bool isLocal)
		{
			SteamId = steamId;
			Name = name;
			IsHost = isHost;
			IsLocal = isLocal;
		}
	}

	/// <summary>
	/// The Steam lobby as ModCore sees it (ModCore <c>LobbyState</c>): members, the owner (= ModCore's host),
	/// the member data every player publishes (<c>modcore.mods</c>, <c>modcore.builds</c>, <c>modcore.civs</c>, <c>v.&lt;key&gt;</c>) and the
	/// freeze state of the lobby rules. Driven only by Facepunch's SteamMatchmaking callbacks (plus the rebuild's own
	/// <see cref="SteamMatchmaking.OnLobbyLeft"/>); nothing is polled.
	/// </summary>
	public static class ModLobby
	{
		public const string ModsKey = "modcore.mods";
		public const string CivsKey = "modcore.civs";
		public const string BuildsKey = "modcore.builds";
		private const string ValuePrefix = "v.";

		private static SteamLobby? lobby;
		private static ulong owner;
		private static LobbyMember[] members = Array.Empty<LobbyMember>();
		private static readonly Dictionary<ulong, HashSet<string>> memberKeys = new Dictionary<ulong, HashSet<string>>();
		private static readonly Dictionary<ulong, HashSet<string>> memberCivs = new Dictionary<ulong, HashSet<string>>();
		private static readonly Dictionary<ulong, Dictionary<string, (string Version, string Build)>> memberBuilds = new Dictionary<ulong, Dictionary<string, (string, string)>>();
		private static readonly Dictionary<ulong, Friend> friends = new Dictionary<ulong, Friend>();
		private static readonly Dictionary<string, string> ownValues = new Dictionary<string, string>(StringComparer.Ordinal);
		private static string publishedMods, publishedBuilds, publishedCivs;

		/// <summary>A match is running (from <c>onStartGame</c> to <c>FullReset</c>).</summary>
		public static bool MatchRunning { get; private set; }

		/// <summary>Rule values are fixed for the coming match: set when the islands start to spawn, before <see cref="MatchRunning"/>.</summary>
		public static bool RulesFrozen { get; private set; }

		public static bool InLobby => lobby.HasValue;

		public static SteamLobby? Current => lobby;

		/// <summary>Steam lobby members (humans only). A fresh array after every change; empty outside a lobby.</summary>
		public static IReadOnlyList<LobbyMember> Members => members;

		/// <summary>ModCore's host: the local player owns the Steam lobby (NOT the game host <c>GameState.OwnerClientId</c>).</summary>
		public static bool IsHost
		{
			get
			{
				ulong me = LocalSteamId;
				return lobby.HasValue && me != 0 && owner == me;
			}
		}

		public static ulong LocalSteamId => SteamClient.IsValid ? SteamClient.SteamId.Value : 0UL;

		/// <summary>Entered or left the lobby, a member joined or left, or the owner changed (not raised for plain data changes).</summary>
		public static event Action Changed;

		/// <summary>The freeze state of the rules changed (rule rows become read-only / editable again).</summary>
		public static event Action FrozenChanged;

		/// <summary>A member's data changed (Steam does not say which key): their player values may be new.</summary>
		public static event Action<ulong> MemberDataChanged;

		// ------------------------------------------------------------------ setup

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void Subscribe()
		{
			// Static events: subscribing before SteamClient.Init is fine (Facepunch raises them once Steam runs).
			SteamMatchmaking.OnLobbyEntered -= OnEntered;
			SteamMatchmaking.OnLobbyEntered += OnEntered;
			SteamMatchmaking.OnLobbyLeft -= OnLeft;
			SteamMatchmaking.OnLobbyLeft += OnLeft;
			SteamMatchmaking.OnLobbyDataChanged -= OnDataChanged;
			SteamMatchmaking.OnLobbyDataChanged += OnDataChanged;
			SteamMatchmaking.OnLobbyMemberDataChanged -= OnMemberDataChanged;
			SteamMatchmaking.OnLobbyMemberDataChanged += OnMemberDataChanged;
			SteamMatchmaking.OnLobbyMemberJoined -= OnMemberJoined;
			SteamMatchmaking.OnLobbyMemberJoined += OnMemberJoined;
			SteamMatchmaking.OnLobbyMemberLeave -= OnMemberGone;
			SteamMatchmaking.OnLobbyMemberLeave += OnMemberGone;
			SteamMatchmaking.OnLobbyMemberDisconnected -= OnMemberGone;
			SteamMatchmaking.OnLobbyMemberDisconnected += OnMemberGone;
			SteamMatchmaking.OnLobbyMemberKicked -= OnMemberRemoved;
			SteamMatchmaking.OnLobbyMemberKicked += OnMemberRemoved;
			SteamMatchmaking.OnLobbyMemberBanned -= OnMemberRemoved;
			SteamMatchmaking.OnLobbyMemberBanned += OnMemberRemoved;
		}

		// ------------------------------------------------------------------ lobby data access

		public static string GetLobbyData(string key)
		{
			if (!lobby.HasValue) return null;
			try { return lobby.Value.GetData(key); }
			catch (Exception e) { Debug.LogWarning("[Mods] reading lobby data failed: " + e.Message); return null; }
		}

		public static bool SetLobbyData(string key, string value)
		{
			if (!lobby.HasValue) return false;
			try { return lobby.Value.SetData(key, value ?? string.Empty); }
			catch (Exception e) { Debug.LogWarning("[Mods] writing lobby data failed: " + e.Message); return false; }
		}

		/// <summary>The member published this rule tag (<c>key@version</c>).</summary>
		public static bool MemberHasKey(ulong steamId, string tag) => memberKeys.TryGetValue(steamId, out HashSet<string> keys) && keys.Contains(tag);

		/// <summary>The mod version a member published a rule key with, or null.</summary>
		public static string MemberVersionOf(ulong steamId, string key)
		{
			if (!memberKeys.TryGetValue(steamId, out HashSet<string> keys)) return null;
			string prefix = key + "@";
			foreach (string k in keys)
				if (k.StartsWith(prefix, StringComparison.Ordinal)) return k.Substring(prefix.Length);
			return null;
		}

		/// <summary>The version and fingerprint a member published for a mod (<c>modcore.builds</c>), or null.</summary>
		public static (string Version, string Build)? MemberBuildOf(ulong steamId, string modId) =>
			memberBuilds.TryGetValue(steamId, out var map) && map.TryGetValue(CleanBuild(modId), out var b) ? b : ((string, string)?)null;

		/// <summary>The member published this civilization tag (<c>key@version</c>, <c>modcore.civs</c>).</summary>
		public static bool MemberHasCivilizationTag(ulong steamId, string tag) => memberCivs.TryGetValue(steamId, out HashSet<string> set) && set.Contains(tag);

		public static string NameOf(ulong steamId)
		{
			for (int i = 0; i < members.Length; i++)
				if (members[i].SteamId == steamId) return members[i].Name;
			return steamId.ToString();
		}

		// ------------------------------------------------------------------ player values ("v.<key>" member data)

		/// <summary>Publishes this player's value (member data <c>v.&lt;key&gt;</c>). Outside a lobby it is kept for this computer only.</summary>
		public static bool SetOwnValue(string key, string value)
		{
			if (string.IsNullOrEmpty(key)) return false;
			value ??= string.Empty;
			if (!lobby.HasValue)
			{
				ownValues[key] = value;
				return false;
			}
			try
			{
				lobby.Value.SetMemberData(ValuePrefix + key, value);
				ownValues[key] = value;
				return true;
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not publish a player value: " + e.Message); return false; }
		}

		/// <summary>A member's value (own values from the local cache); null when empty or unknown.</summary>
		public static string GetMemberValue(ulong steamId, string key)
		{
			if (string.IsNullOrEmpty(key)) return null;
			ulong me = LocalSteamId;
			if (!lobby.HasValue)
			{
				// ModCore: the local player by Steam id or by its match player id (a game without a Steam lobby)
				DiceKingdoms.Game.Player localPlayer = DiceKingdoms.Game.Player.LocalPlayer;
				ulong local = localPlayer != null ? localPlayer.InitialOwnerId : 0UL;
				bool isLocal = steamId != 0 && (steamId == me || steamId == local);
				return isLocal && ownValues.TryGetValue(key, out string mine) ? mine : null;
			}
			if (steamId == me) return ownValues.TryGetValue(key, out string own) ? own : null;
			if (!friends.TryGetValue(steamId, out Friend friend)) return null;
			try
			{
				string v = lobby.Value.GetMemberData(friend, ValuePrefix + key);
				return string.IsNullOrEmpty(v) ? null : v;
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not read a player value: " + e.Message); return null; }
		}

		// ------------------------------------------------------------------ events

		private static bool IsCurrent(SteamLobby other) => lobby.HasValue && lobby.Value.Id.Value == other.Id.Value;

		private static void OnEntered(SteamLobby entered)
		{
			try
			{
				lobby = entered;
				memberKeys.Clear();
				memberCivs.Clear();
				memberBuilds.Clear();
				publishedMods = publishedBuilds = publishedCivs = null;
				Reload();
				CivilizationTable.Clear();
				ReadCivilizationTable(entered);
				PublishMods();
				LobbyRules.ReevaluateAll();
				ModEvents.Raise(Changed, "ModLobby.Changed");
			}
			catch (Exception e) { Debug.LogException(e); }
		}

		private static void OnLeft(SteamLobby left)
		{
			if (IsCurrent(left)) Leave();
		}

		// The game rewrites its own lobby data often: this stays cheap (owner compare, one table string compare, rule re-reads).
		private static void OnDataChanged(SteamLobby changed)
		{
			try
			{
				if (!IsCurrent(changed)) return;
				CheckOwner(changed);
				ReadCivilizationTable(changed);
				LobbyRules.ReevaluateAll();
			}
			catch (Exception e) { Debug.LogException(e); }
		}

		private static void OnMemberDataChanged(SteamLobby changed, Friend member)
		{
			try
			{
				if (!IsCurrent(changed)) return;
				if (ReadMemberMods(changed, member)) ModCivilizations.Guard();
				ModGates.MembersChanged();
				friends[member.Id.Value] = member;
				ModEvents.Raise(MemberDataChanged, member.Id.Value, "ModLobby.MemberDataChanged");
			}
			catch (Exception e) { Debug.LogException(e); }
		}

		private static void OnMemberJoined(SteamLobby changed, Friend member) => OnMemberChange(changed, member, false);

		private static void OnMemberGone(SteamLobby changed, Friend member) => OnMemberChange(changed, member, true);

		private static void OnMemberRemoved(SteamLobby changed, Friend member, Friend by) => OnMemberChange(changed, member, true);

		private static void OnMemberChange(SteamLobby changed, Friend member, bool gone)
		{
			try
			{
				if (!IsCurrent(changed)) return;
				if (gone && member.Id.Value == LocalSteamId)
				{
					Leave();
					return;
				}
				Reload();
				ModCivilizations.Guard();
				LobbyRules.ReevaluateAll();
				ModGates.MembersChanged();
				ModEvents.Raise(Changed, "ModLobby.Changed");
			}
			catch (Exception e) { Debug.LogException(e); }
		}

		/// <summary>Steam announces an owner change with a lobby data update: members and rules follow the new host.</summary>
		private static void CheckOwner(SteamLobby changed)
		{
			ulong now = changed.Owner.Id.Value;
			if (now == owner) return;
			DevLog.Info("[Mods] lobby owner changed.");
			Reload();
			PublishCivilizationTable(); // the new host keeps the table and adds its own missing civilizations
			LobbyRules.ReevaluateAll();
			ModEvents.Raise(Changed, "ModLobby.Changed");
		}

		private static void Leave()
		{
			ownValues.Clear();
			friends.Clear();
			lobby = null;
			owner = 0;
			members = Array.Empty<LobbyMember>();
			memberKeys.Clear();
			memberCivs.Clear();
			memberBuilds.Clear();
			publishedMods = publishedBuilds = publishedCivs = null;
			CivilizationTable.Clear(); // no lobby: civilization numbers are this computer's own again
			LobbyRules.ReevaluateAll();
			ModEvents.Raise(Changed, "ModLobby.Changed");
		}

		// ------------------------------------------------------------------ match lifecycle (called by ModMatch)

		/// <summary>The islands are about to be made (host: SpawnIslands; client: the first island arriving).</summary>
		internal static void FreezeRules(string why)
		{
			if (RulesFrozen) return;
			RulesFrozen = true;
			DevLog.Info("[Mods] lobby rules fixed for the match (" + why + ").");
			CivilizationTable.Freeze();
			LobbyRules.FreezeAll();
			// the host's values for this match: clients that freeze later (late lobby data, a rejoin) use them
			if (IsHost && !SetLobbyData(LobbyRules.DecisionKey, LobbyRules.DescribeDecision()))
				Debug.LogWarning("[Mods] could not publish the host's rule decision.");
			ModEvents.Raise(FrozenChanged, "ModLobby.FrozenChanged");
		}

		private static void UnfreezeRules()
		{
			if (!RulesFrozen) return;
			RulesFrozen = false;
			CivilizationTable.Unfreeze();
			LobbyRules.UnfreezeAll();
			if (IsHost) SetLobbyData(LobbyRules.DecisionKey, string.Empty); // the next match decides again
			ModEvents.Raise(FrozenChanged, "ModLobby.FrozenChanged");
		}

		/// <summary>First call per match: rules freeze (fallback), gates fix their decision. Returns false when already running.</summary>
		internal static bool StartMatch()
		{
			if (MatchRunning) return false;
			MatchRunning = true;
			FreezeRules("match start");
			ModBuildingLimits.ClearFrozen(); // ModCore 1.3.2 ClearMatchDecisions
			ModGates.ResetAll(); // decided again (and cached) on first use during the match
			return true;
		}

		/// <summary>Back in the lobby or menu. Returns true when a match was running.</summary>
		internal static bool EndMatch()
		{
			if (!MatchRunning)
			{
				UnfreezeRules();
				ModFeatures.MatchEnded();
				return false;
			}
			MatchRunning = false;
			ModBuildingLimits.ClearFrozen(); // ModCore 1.3.2 ClearMatchDecisions
			UnfreezeRules();
			ModFeatures.MatchEnded(); // switches changed during the match take effect now
			ModGates.ResetAll();
			return true;
		}

		// ------------------------------------------------------------------ members

		private static void Reload()
		{
			if (!lobby.HasValue) return;
			SteamLobby current = lobby.Value;
			owner = current.Owner.Id.Value;
			ulong me = LocalSteamId;
			List<LobbyMember> list = new List<LobbyMember>(8);
			friends.Clear();
			try
			{
				foreach (Friend friend in current.Members)
				{
					ulong id = friend.Id.Value;
					friends[id] = friend;
					string name = null;
					try { name = friend.Name; }
					catch { /* not cached yet */ }
					list.Add(new LobbyMember(id, string.IsNullOrEmpty(name) ? "Player" : name, id == owner, id == me));
					ReadMemberMods(current, friend);
				}
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not list the lobby members: " + e.Message); }
			members = list.ToArray();
		}

		/// <summary>
		/// Host, at a join approval during a match: reads that member's published mods again from Steam's own copy, in case Steam has the
		/// data but its member-data event was not handled yet (both arrive through Steam's callbacks). Only adds what Steam has: an empty
		/// <c>modcore.mods</c> (not there yet, or the player is not a member now) keeps the keys the events gave. Host decision only; nothing is sent.
		/// </summary>
		internal static void RefreshMember(ulong steamId)
		{
			if (!lobby.HasValue || steamId == 0 || steamId == LocalSteamId) return;
			try
			{
				SteamLobby current = lobby.Value;
				Friend member = friends.TryGetValue(steamId, out Friend known) ? known : new Friend(steamId);
				if (string.IsNullOrEmpty(current.GetMemberData(member, ModsKey))) return;
				ReadMemberMods(current, member);
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not re-read a member's mods: " + e.Message); }
		}

		/// <summary>Reads a member's rule keys, builds and civilizations; true when the civilizations changed.</summary>
		private static bool ReadMemberMods(SteamLobby current, Friend member)
		{
			ulong id = member.Id.Value;
			if (id == LocalSteamId) return false; // our own keys are known without asking Steam
			HashSet<string> keys = LobbyRules.ParseKeys(current.GetMemberData(member, ModsKey));
			if (keys != null) memberKeys[id] = keys; else memberKeys.Remove(id);
			Dictionary<string, (string, string)> builds = ParseBuilds(current.GetMemberData(member, BuildsKey));
			if (builds != null) memberBuilds[id] = builds; else memberBuilds.Remove(id);

			HashSet<string> civs = ParseCivs(current.GetMemberData(member, CivsKey));
			memberCivs.TryGetValue(id, out HashSet<string> before);
			bool changed = before == null ? civs.Count > 0 : !before.SetEquals(civs);
			if (civs.Count > 0) memberCivs[id] = civs; else memberCivs.Remove(id);
			return changed;
		}

		/// <summary>"v3" + "key@version" list; anything else = no civilizations.</summary>
		public static HashSet<string> ParseCivs(string raw)
		{
			HashSet<string> civs = new HashSet<string>(StringComparer.Ordinal);
			if (string.IsNullOrEmpty(raw) || !raw.StartsWith("v3", StringComparison.Ordinal)) return civs;
			foreach (string k in raw.Substring(2).Split(','))
				if (k.Length > 0) civs.Add(k);
			return civs;
		}

		/// <summary>"b1" + ";id|version|fingerprint"; null for anything else (an older ModCore or none).</summary>
		public static Dictionary<string, (string Version, string Build)> ParseBuilds(string raw)
		{
			if (string.IsNullOrEmpty(raw) || !raw.StartsWith("b1", StringComparison.Ordinal)) return null;
			Dictionary<string, (string, string)> map = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
			foreach (string part in raw.Split(';'))
			{
				string[] f = part.Split('|');
				if (f.Length == 3 && f[0].Length > 0) map[f[0]] = (f[1], f[2]);
			}
			return map;
		}

		/// <summary>ModCore <c>LobbyMods.Clean</c> (modcore.builds fields).</summary>
		public static string CleanBuild(string s) => (s ?? string.Empty).Replace(';', '_').Replace('|', '_');

		/// <summary>ModCore <c>LobbyState.CleanCivKey</c> (modcore.civs fields).</summary>
		public static string CleanCiv(string s) => (s ?? string.Empty).Replace(',', '_').Replace(';', '_').Replace('@', '_');

		/// <summary>"b1" + ";id|version|" for every simulation mod that is on (the rebuild's fingerprint is always empty).</summary>
		public static string DescribeBuilds()
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder("b1");
			IReadOnlyList<ModIdentity> simulation = LobbyRules.SimulationMods;
			for (int i = 0; i < simulation.Count; i++)
			{
				ModIdentity m = simulation[i];
				if (ModFeatures.IsOn(m)) sb.Append(';').Append(CleanBuild(m.Id)).Append('|').Append(CleanBuild(m.Version)).Append('|');
			}
			return sb.ToString();
		}

		/// <summary>"v3" + comma list of <c>key@version</c> of every registered civilization (not filtered by a switch, as ModCore).</summary>
		public static string DescribeCivs()
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder("v3");
			IReadOnlyList<ModCivilization> civs = ModCivilizations.All;
			for (int i = 0; i < civs.Count; i++)
			{
				if (i > 0) sb.Append(',');
				sb.Append(ModCivilizations.TagOf(civs[i]));
			}
			return sb.ToString();
		}

		/// <summary>
		/// Tells the other members what this client has (member data <c>modcore.mods</c> / <c>modcore.builds</c> / <c>modcore.civs</c>).
		/// Unchanged texts are not written again.
		/// </summary>
		public static void PublishMods()
		{
			if (!lobby.HasValue) return;
			try
			{
				SteamLobby current = lobby.Value;
				string mods = LobbyRules.DescribeMods();
				string builds = DescribeBuilds();
				string civs = DescribeCivs();
				if (mods != publishedMods) { current.SetMemberData(ModsKey, mods); publishedMods = mods; }
				if (builds != publishedBuilds) { current.SetMemberData(BuildsKey, builds); publishedBuilds = builds; }
				if (civs != publishedCivs) { current.SetMemberData(CivsKey, civs); publishedCivs = civs; }
				memberKeys[LocalSteamId] = LobbyRules.ParseKeys(mods) ?? new HashSet<string>();
				PublishCivilizationTable();
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not publish the mod lists: " + e.Message); }
		}

		/// <summary>Host, before the match: the lobby's civilization table plus this computer's missing civilizations.</summary>
		internal static void PublishCivilizationTable()
		{
			if (!lobby.HasValue || !IsHost || RulesFrozen || ModCivilizations.All.Count == 0) return;
			try
			{
				string existing = lobby.Value.GetData(CivilizationTable.Key);
				string table = CivilizationTable.Build(existing);
				if (table != existing) lobby.Value.SetData(CivilizationTable.Key, table);
				CivilizationTable.Read(table);
			}
			catch (Exception e) { Debug.LogWarning("[Mods] could not publish the civilization table: " + e.Message); }
		}

		private static void ReadCivilizationTable(SteamLobby current)
		{
			try { CivilizationTable.Read(current.GetData(CivilizationTable.Key)); }
			catch (Exception e) { Debug.LogWarning("[Mods] could not read the civilization table: " + e.Message); }
		}
	}

	/// <summary>ModCore's <c>Lobby.PlayerValues</c>: small per-player values in Steam member data (<c>v.&lt;key&gt;</c>).</summary>
	public static class PlayerValues
	{
		public static bool Set(string key, string value) => ModLobby.SetOwnValue(key, value);

		public static string Get(ulong steamId, string key) => ModLobby.GetMemberValue(steamId, key);

		/// <summary>Raised on every member data event of that member (Steam does not say which key changed).</summary>
		public static event Action<ulong> Changed
		{
			add => ModLobby.MemberDataChanged += value;
			remove => ModLobby.MemberDataChanged -= value;
		}
	}
}
