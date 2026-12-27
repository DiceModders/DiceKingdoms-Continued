using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Fivemid.FiveTime;
using Steamworks;
using SteamLobby = Steamworks.Data.Lobby;
using Consts = DiceKingdoms.Meta.MainMenu.LobbyConsts;
using Presence = DiceKingdoms.Meta.MainMenu.RichPresenceConsts;

namespace DiceKingdoms.Meta.Networking
{
	/// <summary>
	/// Steam lobby data exactly as the original game reads and writes it.
	/// Stateless helpers, shared by the host and client paths.
	/// </summary>
	public static class LobbyProtocol
	{
		public const int CUSTOM_MAX_MEMBERS = 12;

		public const int MATCHMAKING_MAX_MEMBERS = MainMenu.MAX_MATCHMAKING_PLAYERS;

		public const float KEEP_ALIVE_PERIOD = 1f;

		public const float FOLLOW_CONSENSUS_PERIOD = 0.5f;

		public static readonly TimeSpan KeepAliveTolerance = TimeSpan.FromSeconds(10.0);

		/// <summary>Accept-client retry: 40 tries, 50 ms apart.</summary>
		public const int ACCEPT_TRIES = 40;

		public static readonly TimeSpan AcceptRetryDelay = TimeSpan.FromMilliseconds(50.0);

		public static readonly string[] NtpHosts = { "pool.ntp.org", "time.google.com", "time.cloudflare.com", "ntp.tencent.com" };

		// Error texts shown by the original (English, same wording).
		public const string ERROR_LOBBY_NOT_FOUND = "Lobby not found.";
		public const string ERROR_INVENTORY_NOT_FOUND = "Inventory not found.";
		public const string ERROR_INVENTORY_FAILED = "Failed retrieving inventory: ";
		public const string ERROR_CANCELED = "Canceled.";

		public static string VersionMismatch(string local, string remote) =>
			"Cannot join a lobby with a different version. Local=" + local + " Remote=" + remote + ".";

		// ---- keep-alive ----

		public static string EncodeKeepAlive() => FiveTime.UtcTime.ToBinary().ToString("X", CultureInfo.InvariantCulture);

		public static bool DecodeKeepAlive(string encoded)
		{
			if (!long.TryParse(encoded, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long binary))
				return false;
			DateTime then;
			try { then = DateTime.FromBinary(binary); }
			catch (ArgumentException) { return false; }
			TimeSpan age = FiveTime.UtcTime - then;
			return age < KeepAliveTolerance && -age < KeepAliveTolerance;
		}

		// ---- keys ----

		public static string PlayerKey(SteamId steamId) => "player_" + steamId.Value.ToString(CultureInfo.InvariantCulture);

		public static string PlayerEntry(ulong ownerId) => Consts.PLAYERS_PLAYER + ownerId.ToString(CultureInfo.InvariantCulture);

		public static string AiEntry(string userName) => Consts.PLAYERS_AI + userName;

		// ---- owner setup (first pass over a lobby we own) ----

		/// <summary>Initialises a fresh lobby. Returns false when "players" was already set.</summary>
		public static bool InitializeIfFresh(SteamLobby lobby, Version version, bool matchmaking)
		{
			if (!string.IsNullOrEmpty(lobby.GetData(Consts.PLAYERS)))
				return false;
			if (matchmaking) lobby.SetInvisible(); else lobby.SetFriendsOnly();
			lobby.MaxMembers = matchmaking ? MATCHMAKING_MAX_MEMBERS : CUSTOM_MAX_MEMBERS;
			lobby.SetData(Consts.VERSION, version.Render);
			lobby.SetData(Consts.MATCHMAKING, matchmaking ? bool.TrueString : bool.FalseString);
			lobby.SetData(Consts.PLAYERS, PlayerEntry(SteamClient.SteamId));
			lobby.SetData(Consts.PROGRESS, Consts.PROGRESS_PREPARING);
			lobby.SetData(Consts.KEEP_ALIVE, EncodeKeepAlive());
			return true;
		}

		public static bool VersionMatches(SteamLobby lobby, Version version, out string lobbyVersion)
		{
			lobbyVersion = lobby.GetData(Consts.VERSION);
			return lobbyVersion == version.Render;
		}

		// ---- member state ----

		public static void SetHosting(SteamLobby lobby) =>
			lobby.SetMemberData(Consts.CONNECTED_TO, SteamClient.SteamId.Value.ToString(CultureInfo.InvariantCulture));

		public static void SetJoining(SteamLobby lobby, SteamId host)
		{
			lobby.SetMemberData(Consts.CONNECTED_TO, host.Value.ToString(CultureInfo.InvariantCulture));
			lobby.SetMemberData(Consts.KEEP_ALIVE, string.Empty);
		}

		public static void ClearMember(SteamLobby lobby)
		{
			lobby.SetMemberData(Consts.CONNECTED_TO, string.Empty);
			lobby.SetMemberData(Consts.KEEP_ALIVE, string.Empty);
		}

		/// <summary>Host heartbeat. Returns false when this host does not own the lobby.</summary>
		public static bool KeepAlive(SteamLobby lobby)
		{
			string now = EncodeKeepAlive();
			bool owner = lobby.IsOwnedBy(SteamClient.SteamId);
			if (owner)
				lobby.SetData(Consts.KEEP_ALIVE, now);
			lobby.SetMemberData(Consts.KEEP_ALIVE, now);
			return owner;
		}

		public static bool IsMember(SteamLobby lobby, SteamId steamId)
		{
			foreach (Friend member in lobby.Members)
				if (member.Id == steamId)
					return true;
			return false;
		}

		// ---- host-side lobby data ----

		public readonly struct PlayerRow
		{
			public readonly bool IsAI;
			public readonly string UserName;
			public readonly ulong InitialOwnerId;

			public PlayerRow(bool isAI, string userName, ulong initialOwnerId)
			{
				IsAI = isAI;
				UserName = userName;
				InitialOwnerId = initialOwnerId;
			}
		}

		public static void RefreshPlayers(SteamLobby lobby, IReadOnlyList<PlayerRow> players)
		{
			// Built-in mods (Tweaks next host): the host's chosen next host is written first, so every client's HostConsensus picks it
			// (the mod moved that line to the front after each refresh). 0 = the game's order.
			ulong first = DiceKingdoms.Mods.TweaksFeature.ChosenNextHost;
			int firstIndex = -1;
			if (first != 0)
			{
				for (int i = 0; i < players.Count; i++)
					if (!players[i].IsAI && players[i].InitialOwnerId == first)
						firstIndex = i;
			}
			StringBuilder builder = new StringBuilder(players.Count * 20);
			if (firstIndex >= 0)
				builder.Append(PlayerEntry(first));
			for (int i = 0; i < players.Count; i++)
			{
				if (i == firstIndex) continue;
				if (builder.Length > 0) builder.Append('\n');
				PlayerRow row = players[i];
				builder.Append(row.IsAI ? AiEntry(row.UserName) : PlayerEntry(row.InitialOwnerId));
			}
			lobby.SetData(Consts.PLAYERS, builder.ToString());
		}

		/// <summary>
		/// Built-in mods (Tweaks next host, the mod's NextHost.Enforce): moves the entry of <paramref name="ownerId"/> to the front of "players",
		/// the game's host candidate list (during a match nobody rewrites it, so the choice is written here at once). 1 = it is (now) first,
		/// 0 = the player is not in the list, -1 = the lobby data was not written.
		/// </summary>
		public static int MoveToFront(SteamLobby lobby, ulong ownerId)
		{
			string data = lobby.GetData(Consts.PLAYERS) ?? string.Empty;
			string[] lines = data.Split('\n');
			int at = Array.IndexOf(lines, PlayerEntry(ownerId));
			if (at < 0) return 0;
			if (at == 0) return 1;
			StringBuilder builder = new StringBuilder(data.Length);
			builder.Append(lines[at]);
			for (int i = 0; i < lines.Length; i++)
			{
				if (i == at) continue;
				builder.Append('\n').Append(lines[i]);
			}
			return lobby.SetData(Consts.PLAYERS, builder.ToString()) ? 1 : -1;
		}

		public static void MarkStarted(SteamLobby lobby, IReadOnlyList<PlayerRow> players)
		{
			lobby.SetData(Consts.PROGRESS, Consts.PROGRESS_RUNNING);
			for (int i = 0; i < players.Count; i++)
				if (!players[i].IsAI)
					lobby.SetData(PlayerKey(players[i].InitialOwnerId), Consts.PLAYER_VALUE);
		}

		// ---- host consensus ----

		/// <summary>
		/// Same rule as the original: candidates are the human entries of "players"; each candidate votes for the
		/// SteamId in its "connected-to"; the result is the first candidate with a live keep-alive and strictly
		/// the most votes.
		/// </summary>
		public static SteamId? HostConsensus(SteamLobby lobby, StringBuilder debug = null)
		{
			string players = lobby.GetData(Consts.PLAYERS) ?? string.Empty;
			List<ulong> candidates = new List<ulong>(8);
			foreach (string line in players.Split('\n'))
			{
				if (line.StartsWith(Consts.PLAYERS_PLAYER, StringComparison.Ordinal)
					&& ulong.TryParse(line.AsSpan(Consts.PLAYERS_PLAYER.Length), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id))
					candidates.Add(id);
			}

			int count = candidates.Count;
			int[] votes = new int[count];
			bool[] alive = new bool[count];
			for (int i = 0; i < count; i++)
			{
				Friend member = new Friend(candidates[i]);
				if (ulong.TryParse(lobby.GetMemberData(member, Consts.CONNECTED_TO), NumberStyles.None, CultureInfo.InvariantCulture, out ulong vote))
					for (int j = 0; j < count; j++)
						if (candidates[j] == vote)
							votes[j]++;
				alive[i] = DecodeKeepAlive(lobby.GetMemberData(member, Consts.KEEP_ALIVE));
			}

			int best = -1;
			for (int i = 0; i < count; i++)
				if (alive[i] && (best < 0 || votes[i] > votes[best]))
					best = i;

			if (debug != null)
			{
				debug.AppendLine("Host consensus").AppendLine("players: " + players);
				for (int i = 0; i < count; i++)
					debug.AppendLine($"{i}: {candidates[i]} alive={alive[i]} votes={votes[i]}");
				debug.AppendLine("result: " + (best < 0 ? "none" : candidates[best].ToString(CultureInfo.InvariantCulture)));
			}
			return best < 0 ? (SteamId?)null : candidates[best];
		}

		// ---- rich presence ----

		public static void SetRichPresence(string connect, string status, string gameType, string turn, string group, string groupSize)
		{
			SteamFriends.SetRichPresence(Presence.CONNECT, connect);
			SteamFriends.SetRichPresence(Presence.STATUS, status);
			SteamFriends.SetRichPresence(Presence.GAME_TYPE, gameType);
			SteamFriends.SetRichPresence(Presence.TURN, turn);
			SteamFriends.SetRichPresence(Presence.STEAM_DISPLAY, "#Status");
			SteamFriends.SetRichPresence(Presence.STEAM_PLAYER_GROUP, group);
			SteamFriends.SetRichPresence(Presence.STEAM_PLAYER_GROUP_SIZE, groupSize);
		}

		public static void SetInLobbyRichPresence(SteamLobby lobby)
		{
			string id = lobby.Id.Value.ToString(CultureInfo.InvariantCulture);
			SetRichPresence(id, Presence.STATUS_IN_LOBBY, null, null, id, lobby.MemberCount.ToString(CultureInfo.InvariantCulture));
		}
	}
}
