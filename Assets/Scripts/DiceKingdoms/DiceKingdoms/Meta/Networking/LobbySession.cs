using System;
using System.Collections;
using System.Text;
using System.Threading.Tasks;
using MLAPI;
using MLAPI.Transports.Tasks;
using Steamworks;
using UnityEngine;
using Utility.Steamworks;
using SteamLobby = Steamworks.Data.Lobby;

namespace DiceKingdoms.Meta.Networking
{
	/// <summary>What the lobby flow needs from the game scene (implemented by GameState in step 3).</summary>
	public interface ILobbyGame
	{
		bool GameStarted { get; }

		/// <summary>Raised once when the host starts the match.</summary>
		event Action StartGame;

		/// <summary>Raised when the player leaves the game (argument: optional error).</summary>
		event Action<string> Exiting;

		/// <summary>Host migration: rebuild the match from the last snapshot. False = cannot continue.</summary>
		bool Restore();

		/// <summary>Drop all networked state before reconnecting to a new host.</summary>
		void FullReset();

		void Exit(string error);
	}

	/// <summary>
	/// In-game half of the original's lobby joining (LateInit, Host, Join, KeepAlive,
	/// WaitForTasks, OnDisconnect, Stop), rewritten as one object. Behaviour and lobby data match the original;
	/// the only additions are logging and explicit disposal.
	/// </summary>
	public sealed class LobbySession : IDisposable
	{
		private SteamLobby lobby; // mutable struct handle (Owner setter)
		private readonly NetworkingManager networking;
		private readonly SteamworksTransport transport;
		private readonly ILobbyGame game;
		private readonly MonoBehaviour runner;

		private Coroutine keepAlive;
		private Coroutine waitForTasks;
		private Coroutine followConsensus;
		private bool disposed;

		public bool IsMatchmaking { get; }

		public bool IsHost { get; private set; }

		public SteamId? HostId { get; private set; }

		/// <summary>Raised on the host when the match starts (used to refresh lobby data).</summary>
		public event Action HostStarted;

		/// <summary>Raised on the host right after hosting a lobby that has not started yet.</summary>
		public event Action HostingLobby;

		/// <summary>Raised on a new host after the match was restored from a snapshot.</summary>
		public event Action Restored;

		public LobbySession(SteamLobby lobby, bool isMatchmaking, NetworkingManager networking, SteamworksTransport transport, ILobbyGame game)
		{
			this.lobby = lobby;
			IsMatchmaking = isMatchmaking;
			this.networking = networking != null ? networking : throw new ArgumentNullException(nameof(networking));
			this.transport = transport != null ? transport : throw new ArgumentNullException(nameof(transport));
			this.game = game ?? throw new ArgumentNullException(nameof(game));
			runner = networking;
		}

		public SteamLobby Lobby => lobby;

		/// <summary>Original LateInit: wait one frame, then host (owner) or join the consensus host.</summary>
		public IEnumerator LateInit(bool isOwner)
		{
			yield return new WaitForEndOfFrame();
			if (isOwner)
			{
				Host();
				yield break;
			}
			StringBuilder debug = new StringBuilder();
			SteamId? host = LobbyProtocol.HostConsensus(lobby, debug);
			Debug.Log(debug.ToString());
			if (host.HasValue)
				Join(host.Value);
			else
				game.Exit("No host available.");
		}

		// ---- host ----

		public void Host()
		{
			Debug.Log($"Hosting as {SteamClient.Name} ({SteamClient.SteamId}).");
			IsHost = true;
			HostId = SteamClient.SteamId;
			LobbyProtocol.SetHosting(lobby);
			transport.acceptClientAsync = AcceptClientAsync;
			networking.StartHost();
			keepAlive = runner.StartCoroutine(KeepAlive());

			if (!game.GameStarted)
			{
				game.StartGame += OnStartGame;
				HostingLobby?.Invoke();
			}
			else if (!game.Restore())
			{
				Debug.Log("Could not restore.");
				StopHosting(null);
				return;
			}
			else
			{
				Restored?.Invoke();
			}
			followConsensus = runner.StartCoroutine(FollowConsensus());
			game.Exiting += StopHosting;
		}

		/// <summary>Every 0.5 s: if the lobby agrees on another host, step down and join it.</summary>
		private IEnumerator FollowConsensus()
		{
			WaitForSeconds wait = new WaitForSeconds(LobbyProtocol.FOLLOW_CONSENSUS_PERIOD);
			while (true)
			{
				yield return wait;
				SteamId? host = LobbyProtocol.HostConsensus(lobby);
				if (host.HasValue && host.Value != SteamClient.SteamId)
				{
					followConsensus = null;
					StopHosting(null);
					Join(host.Value);
					yield break;
				}
			}
		}

		private async Task<bool> AcceptClientAsync(SteamId steamId)
		{
			for (int i = 0; i < LobbyProtocol.ACCEPT_TRIES; i++)
			{
				if (LobbyProtocol.IsMember(lobby, steamId))
					return true;
				await Task.Delay(LobbyProtocol.AcceptRetryDelay);
			}
			return false;
		}

		private IEnumerator KeepAlive()
		{
			WaitForSeconds wait = new WaitForSeconds(LobbyProtocol.KEEP_ALIVE_PERIOD);
			while (networking.IsServer)
			{
				if (!LobbyProtocol.KeepAlive(lobby))
					Debug.LogWarning("Missing lobby ownership to update keep alive.");
				yield return wait;
			}
		}

		private void OnStartGame()
		{
			game.StartGame -= OnStartGame;
			HostStarted?.Invoke();
		}

		private void StopHosting(string error)
		{
			game.Exiting -= StopHosting;
			game.StartGame -= OnStartGame;
			if (keepAlive != null) runner.StopCoroutine(keepAlive);
			keepAlive = null;
			if (followConsensus != null) runner.StopCoroutine(followConsensus);
			followConsensus = null;
			LobbyProtocol.ClearMember(lobby);
			networking.StopHost(); // unconditional, like the original
			game.FullReset();
			IsHost = false;
		}

		// ---- client ----

		public void Join(SteamId host)
		{
			Debug.Log($"Joining {new Friend(host).Name} ({host}).");
			IsHost = false;
			HostId = host;
			LobbyProtocol.SetJoining(lobby, host);
			transport.connectToSteamId = host;
			SocketTasks tasks = networking.StartClient();
			waitForTasks = runner.StartCoroutine(WaitForTasks(host, tasks));
			game.Exiting += StopClient;
		}

		private IEnumerator WaitForTasks(SteamId host, SocketTasks tasks)
		{
			bool stillConsensus = true;
			while (stillConsensus && !tasks.IsDone)
			{
				yield return null;
				SteamId? consensus = LobbyProtocol.HostConsensus(lobby);
				stillConsensus = consensus.HasValue && consensus.Value == host;
			}
			waitForTasks = null;
			networking.OnClientDisconnectCallback += OnDisconnect;
			if (stillConsensus && tasks.Success)
			{
				DevLog.Info($"Connected to {new Friend(host).Name} ({host}).");
				if (lobby.IsOwnedBy(SteamClient.SteamId))
				{
					DevLog.Info("Giving lobby ownership to the host.");
					lobby.Owner = new Friend(host);
				}
				yield break;
			}
			OnDisconnect(SteamClient.SteamId);
		}

		private void OnDisconnect(ulong clientId)
		{
			DevLog.Info("Disconnected from the host.");
			StopClient(null);
			if (!game.GameStarted)
			{
				game.Exit("Disconnected: " + SteamworksTransport.LastClientDisconnectReason + ".");
				return;
			}
			game.FullReset();
			StringBuilder debug = new StringBuilder();
			SteamId? host = LobbyProtocol.HostConsensus(lobby, debug);
			Debug.Log(debug.ToString());
			if (host.HasValue) Join(host.Value); else Host();
		}

		private void StopClient(string error)
		{
			game.Exiting -= StopClient;
			if (waitForTasks != null) runner.StopCoroutine(waitForTasks);
			waitForTasks = null;
			LobbyProtocol.ClearMember(lobby);
			networking.OnClientDisconnectCallback -= OnDisconnect;
			if (networking.IsClient && !networking.IsServer) networking.StopClient();
		}

		public void Dispose()
		{
			if (disposed) return;
			disposed = true;
			if (IsHost) StopHosting(null); else StopClient(null);
			lobby.Leave();
		}
	}
}
