using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Meta;
using Steamworks;
using UnityEngine;
using UnityEngine.Assertions;
using Utility.Steamworks;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// In-match lobby panel: player slots, Play (host) / Ready (clients), Add AI, Invite friends and the lobby settings.
	/// With teams on, the host keeps every team's players packed at the top of its column, colored by position.
	/// </summary>
	public class StartGame : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private BaseButton buttonPlay;

		[SerializeField]
		private RectTransform readyArea;

		[SerializeField]
		private Toggle readyToggle;

		[SerializeField]
		private BaseButton buttonAddAI;

		[SerializeField]
		private BaseButton buttonInviteFriends;

		[SerializeField]
		private PlayerColors playerColors;

		[SerializeField]
		private Transform teamHeadersHolder;

		[SerializeField]
		[Header("Lobby Settings")]
		private SettingSetInterface lobbySettingsInterface;

		[SerializeField]
		private BaseButton lobbySettingsButton;

		[SerializeField]
		private RectTransform lobbySettingsViewport;

		private GameState gameState;

		private StartGamePlayerEntry[] entries;

		private StartGameTeamHeader[] teamHeaders;

		public bool isMatchmaking;

		public bool isSolo;

		// Rebuild: the settings panel's interactable state is pushed only when it changes.
		private bool? settingsInteractable;

		// Rebuild: rows the panel (re)generates start as their prefab (interactable); the cached state no longer holds for them.
		private System.Action<SettingSetInterface> onSettingsGenerated;

		private LobbySettings subscribedSettings;

		/// <summary>Rebuild: the lobby settings panel (its narrow rows are the template of the built-in mods' small windows).</summary>
		public SettingSetInterface LobbySettingsPanel => lobbySettingsInterface;

		protected void Awake()
		{
			gameState = FindFirstObjectByType<GameState>();
			global::Utility.TaskbarNotify.TaskbarNotify.NotifyIfUnfocused();
			entries = GetComponentsInChildren<StartGamePlayerEntry>();
			teamHeaders = teamHeadersHolder.GetComponentsInChildren<StartGameTeamHeader>();
		}

		// Rebuild: subscribed on every enable (the original subscribed once in Start and dropped it on the first disable).
		protected void OnEnable()
		{
			SubscribeLobbySettings();
		}

		private void SubscribeLobbySettings()
		{
			if (subscribedSettings == null && gameState.LobbySettings != null)
			{
				subscribedSettings = gameState.LobbySettings;
				subscribedSettings.OnChange += OnLobbySettingsChange;
			}
		}

		protected void Start()
		{
			SubscribeLobbySettings();
			if (!lobbySettingsViewport.gameObject.activeSelf)
			{
				lobbySettingsViewport.gameObject.SetActive(true);
			}
			// Built-in mods: the lobby rules are listed after the game's own lobby settings.
			DiceKingdoms.Mods.LobbyRulesBlock.AttachTo(lobbySettingsInterface);
			// The original pushed Interactable every frame; with the cache, freshly generated rows (panel opened by the button or by a
			// host change arriving while it was closed, or rebuilt for the mod rows) must get it again, or a client could edit them.
			onSettingsGenerated ??= _ => settingsInteractable = null;
			lobbySettingsInterface.Generated -= onSettingsGenerated;
			lobbySettingsInterface.Generated += onSettingsGenerated;
			lobbySettingsInterface.SettingSet = gameState.LobbySettings;
			lobbySettingsButton.onClick += ToggleLobbySettings;
			buttonPlay.onClick += OnPlay;
			readyToggle.onChange += OnReadyChange;
			buttonAddAI.onClick += OnAddAI;
			if (SteamworksInit.Instance != null && !isSolo && !isMatchmaking)
			{
				buttonInviteFriends.onClick += OnInviteFriends;
			}
			else
			{
				buttonInviteFriends.Interactable = false;
			}
		}

		protected void OnDisable()
		{
			if (subscribedSettings != null)
			{
				subscribedSettings.OnChange -= OnLobbySettingsChange;
				subscribedSettings = null;
			}
		}

		// A settings change (from the host) opens the settings panel so everyone sees it.
		private void OnLobbySettingsChange()
		{
			if (!lobbySettingsViewport.gameObject.activeSelf)
			{
				lobbySettingsViewport.gameObject.SetActive(true);
			}
		}

		private void ToggleLobbySettings()
		{
			GameObject viewport = lobbySettingsViewport.gameObject;
			viewport.SetActive(!viewport.activeSelf);
			if (viewport.activeSelf)
			{
				SetSettingsInteractable(gameState.IsOwner && !isMatchmaking);
			}
		}

		private void OnPlay()
		{
			gameState.startGame = true;
			buttonPlay.gameObject.SetActive(false);
		}

		private static void OnReadyChange(bool value)
		{
			Player.LocalPlayer.StartGameReady = value;
		}

		private void OnAddAI()
		{
			gameState.AddAI(null, null);
		}

		// The rich presence "connect" value is the current lobby id.
		private static void OnInviteFriends()
		{
			SteamId lobby = ulong.Parse(SteamFriends.GetRichPresence("connect"));
			SteamFriends.OpenGameInviteOverlay(lobby);
		}

		private void SetSettingsInteractable(bool value)
		{
			if (settingsInteractable == value)
			{
				return;
			}
			settingsInteractable = value;
			lobbySettingsInterface.Interactable = value;
		}

		private int Slot(int team, int position)
		{
			return team + position * playerColors.Teams.Length;
		}

		private PlayerColor TeamColor(int team, int position)
		{
			return gameState.shuffledTeams[team].Colors[position];
		}

		// Everyone is ready: AI players and the host count as ready.
		private bool AllReady(List<Player> players)
		{
			ulong host = gameState.OwnerClientId;
			for (int i = 0; i < players.Count; i++)
			{
				Player player = players[i];
				if (!player.IsAI && player.InitialOwnerId != host && !player.StartGameReady)
				{
					return false;
				}
			}
			return true;
		}

		private static Player PlayerInSlot(List<Player> players, int slot)
		{
			for (int i = 0; i < players.Count; i++)
			{
				if (players[i].StartGameSlot == slot)
				{
					return players[i];
				}
			}
			return null;
		}

		protected void Update()
		{
			List<Player> players = gameState.Players;
			bool isHost = gameState.IsOwner;
			if (isMatchmaking || isSolo)
			{
				buttonInviteFriends.Interactable = false;
			}

			if (!isMatchmaking)
			{
				lobbySettingsButton.gameObject.SetActive(true);
				buttonPlay.gameObject.SetActive(true);
				buttonAddAI.gameObject.SetActive(true);
				buttonInviteFriends.gameObject.SetActive(true);
				if (isHost)
				{
					buttonPlay.gameObject.SetActive(true);
					readyArea.gameObject.SetActive(false);
					buttonPlay.Interactable = AllReady(players);
				}
				else
				{
					buttonPlay.gameObject.SetActive(false);
					readyArea.gameObject.SetActive(true);
					if (Player.LocalPlayer != null)
					{
						readyToggle.Value = Player.LocalPlayer.StartGameReady;
					}
				}
				buttonAddAI.Interactable = isHost;
				SetSettingsInteractable(isHost);
			}
			else
			{
				lobbySettingsButton.gameObject.SetActive(false);
				buttonPlay.gameObject.SetActive(false);
				buttonAddAI.gameObject.SetActive(false);
				buttonInviteFriends.gameObject.SetActive(false);
				readyArea.gameObject.SetActive(false);
				SetSettingsInteractable(false);
			}

			bool teams = gameState.LobbySettings.Teams;
			teamHeadersHolder.gameObject.SetActive(teams);
			for (int i = 0; i < teamHeaders.Length; i++)
			{
				teamHeaders[i].Team = gameState.shuffledTeams[i];
			}

			if (teams && isHost)
			{
				PackTeams(players);
			}

			for (int slot = 0; slot < entries.Length; slot++)
			{
				entries[slot].player = PlayerInSlot(players, slot);
			}
		}

		// Per team column: move players up to fill gaps and give each the team color of its position.
		private void PackTeams(List<Player> players)
		{
			int teamCount = playerColors.Teams.Length;
			for (int team = 0; team < teamCount; team++)
			{
				int position = -1;
				for (int i = 0; i < playerColors.colorsPerTeam; i++)
				{
					Player player = PlayerInSlot(players, Slot(team, i));
					if (player == null)
					{
						continue;
					}
					position++;
					int slot = Slot(team, position);
					player.JoinStartGameSlot(slot);
					Assert.AreEqual(slot, player.StartGameSlot, "Player slot successfully set.");
					player.SetColor(TeamColor(team, position));
				}
			}
		}
	}
}
