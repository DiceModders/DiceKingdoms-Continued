using System;
using System.Collections.Generic;
using Fivemid.FiveTime;
using MLAPI;
using Steamworks;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Fixes 1.0.0: local fixes of the game's own lobby code; nothing changes the simulation, nothing is published.
	/// <list type="bullet">
	/// <item>Lobby owner: a Steam lobby OWNER connected as MLAPI client to another player's game hands the lobby to that game host (Steam's
	/// SetLobbyOwner), so the host's keep-alive keeps the match joinable after a host change. Checked when the match starts or is joined again and
	/// on every lobby change (members, owner).</item>
	/// <item>Clock: when Steam runs and no internet time (NTP) has corrected the clock yet, the correction is set from Steam's server time if the PC
	/// clock is 2 s or more off; a later NTP answer replaces it (keep-alives compare clocks within 10 s).</item>
	/// </list>
	/// </summary>
	public static class FixesFeature
	{
		private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);
		private static bool installed;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			ModMatch.Started += () => CheckOwner("match started");
			ModMatch.Rejoined += () => CheckOwner("match joined again");
			ModLobby.Changed += () => CheckOwner("lobby changed");
			SteamworksInit.Started += FixClock;
			ModFeatures.Fixes.Changed += on =>
			{
				if (!on)
				{
					FiveTime.Fallback = null; // the original's error lines again
					return;
				}
				CheckOwner("switched on");
				FixClock();
			};
			ModFeatures.Fixes.MarkAvailable();
		}

		private static void CheckOwner(string why)
		{
			try
			{
				if (!ModFeatures.Fixes.IsOn || !SteamClient.IsValid) return;
				Steamworks.Data.Lobby? current = ModLobby.Current;
				if (!current.HasValue) return;
				NetworkingManager nm = NetworkingManager.Singleton;
				if (nm == null || nm.IsServer || !nm.IsConnectedClient) return; // only a client knows the host is somebody else
				if (!(nm.NetworkConfig?.NetworkTransport is SteamworksTransport transport)) return;
				ulong host = transport.connectToSteamId, me = SteamClient.SteamId.Value;
				if (host == 0 || host == me) return;
				Steamworks.Data.Lobby lobby = current.Value;
				if (!lobby.IsOwnedBy(SteamClient.SteamId)) return;
				bool member = false;
				IReadOnlyList<LobbyMember> members = ModLobby.Members;
				for (int i = 0; i < members.Count; i++)
					if (members[i].SteamId == host) member = true;
				if (!member) return;
				lobby.Owner = new Friend(host);
				DevLog.Info($"[Mods] lobby handed to the game host {host} ({why}), so its keep-alive keeps the match joinable.");
			}
			catch (Exception e) { Debug.LogWarning("[Mods] lobby owner check: " + e.Message); }
		}

		private static void FixClock()
		{
			try
			{
				if (!ModFeatures.Fixes.IsOn || !SteamClient.IsValid || FiveTime.DeltaTime.Ticks != 0 || FiveTime.Synchronized) return; // NTP already answered
				TimeSpan delta = SteamUtils.SteamServerTime - DateTime.UtcNow;
				// Steam's server time stands in for NTP from now on (FiveTime then reports an unreachable NTP once, as a warning, not as an error)
				FiveTime.Fallback = "Steam's server time";
				if (delta.Duration() < Tolerance)
				{
					DevLog.Info($"[Mods] clock: the PC clock agrees with Steam's time ({delta.TotalSeconds:0.0} s); it stands in until internet time answers.");
					return;
				}
				if (FiveTime.SetFallbackCorrection(delta))
					DevLog.Info($"[Mods] no internet time yet; the PC clock is {delta.TotalSeconds:0} s off Steam's time, corrected.");
			}
			catch (Exception e) { Debug.LogWarning("[Mods] clock: " + e.Message); }
		}
	}
}
