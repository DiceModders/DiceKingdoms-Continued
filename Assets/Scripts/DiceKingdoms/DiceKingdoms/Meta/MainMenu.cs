using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta.Networking;
using Fivemid.FiveTime;
using JetBrains.Annotations;
using MLAPI;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using Utility.Steamworks;
using UObject = UnityEngine.Object;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Main menu: buttons, friends/lobby list, quick-match search, lobby join/create and the hand-over to the game scene.
	/// Lobby data, timings and Steam call order follow the original.
	/// </summary>
	public class MainMenu : MonoBehaviour
	{
		private struct Matchmaking
		{
			public Task<Lobby[]> Query { get; set; }

			public float? CoolDownUntil { get; set; }

			public float StartTime { get; }

			public Matchmaking(float startTime)
			{
				Query = null;
				CoolDownUntil = null;
				StartTime = startTime;
			}
		}

		private struct JoiningLobby
		{
			public bool IsOwner { get; set; }

			public bool IsMatchmaking { get; }

			public Task<Lobby?> Lobby { get; }

			public SteamId? LobbyId { get; }

			public Lobby? LobbyResult => Lobby.IsCompletedSuccessfully ? Lobby.Result : null;

			public Task<InventoryResult?> Inventory { get; }

			public bool Joined { get; set; }

			/// <summary>Starts the inventory request right after the lobby request (original order).</summary>
			public JoiningLobby(bool isOwner, bool isMatchmaking, Task<Lobby?> lobby, SteamId? lobbyId = null)
			{
				IsOwner = isOwner;
				IsMatchmaking = isMatchmaking;
				Lobby = lobby;
				LobbyId = lobbyId;
				Inventory = SteamworksInit.IsSteamAndDemo ? NoInventory : SteamInventory.GetAllItemsAsync();
				Joined = false;
			}
		}

		public static class LobbyConsts
		{
			public const string VERSION = "version";

			public const string PLAYERS = "players";

			public const string PLAYERS_AI = "AI";

			public const string PLAYERS_PLAYER = "P";

			public const string PROGRESS = "progress";

			public const string PROGRESS_PREPARING = "p";

			public const string PROGRESS_RUNNING = "r";

			public const string PROGRESS_ENDED = "e";

			public const string KEEP_ALIVE = "keep-alive";

			public const string CONNECTED_TO = "connected-to";

			public const string MATCHMAKING = "matchmaking";

			public const string MATCHMAKING_START_ANYWAYS = "matchmaking_start_anyways";

			public const string MATCHMAKING_FILL_AI = "matchmaking_fill_ai";

			public const string PLAYER_VALUE = "member";

			public const string LOBBY_CODE = "code";

			public static string PlayerKey(SteamId steamId) => LobbyProtocol.PlayerKey(steamId);
		}

		private class FriendLobby
		{
			public Lobby lobby;

			public readonly LobbyVisual visual;

			public bool toRemove;

			/// <summary>Member list handed to the visual (reused between refreshes).</summary>
			public readonly List<LobbyVisual.Member> members = new List<LobbyVisual.Member>(LobbyProtocol.CUSTOM_MAX_MEMBERS);

			public FriendLobby(Lobby lobby, LobbyVisual visual)
			{
				this.lobby = lobby;
				this.visual = visual;
			}
		}

		public static class RichPresenceConsts
		{
			public const string CONNECT = "connect";

			public const string STATUS = "status";

			public const string STATUS_MAIN_MENU = "MAIN_MENU";

			public const string STATUS_SEARCHING = "SEARCHING";

			public const string STATUS_IN_LOBBY = "IN_LOBBY";

			public const string STATUS_IN_GAME = "IN_GAME";

			public const string GAME_TYPE = "game_type";

			public const string GAME_TYPE__SOLO = "solo";

			public const string GAME_TYPE__QUICK_MATCH = "quick-match";

			public const string GAME_TYPE__CUSTOM_GAME = "custom-game";

			public const string TURN = "turn";

			public const string STEAM_DISPLAY = "steam_display";

			public const string STEAM_PLAYER_GROUP = "steam_player_group";

			public const string STEAM_PLAYER_GROUP_SIZE = "steam_player_group_size";
		}

		// Rebuild: no Training (tutorial) mode - button, "recommend tutorial" hint and flow removed.
		[SerializeField]
		[Header("Buttons")]
		private ButtonLabel soloButton;

		[SerializeField]
		private ButtonLabel matchmakingButton;

		[SerializeField]
		private BaseButton customGameButton;

		[SerializeField]
		private BaseButton discordButton;

		[SerializeField]
		private BaseButton steamButton;

		[SerializeField]
		private BaseButton aboutButton;

		[SerializeField]
		private BaseButton rulesButton;

		[SerializeField]
		private BaseButton rulesButtonLeft;

		[SerializeField]
		private BaseButton settingsButton;

		[SerializeField]
		private BaseButton exitButton;

		[SerializeField]
		private BaseButton storeButton;

		[SerializeField]
		[Header("Scenes")]
		private string gameScene;

		private string menuScene;

		[SerializeField]
		[Header("Prefabs")]
		private LobbyVisual lobbyVisualPrefab;

		[SerializeField]
		private FriendRowVisual friendRowVisualPrefab;

		[Header("Holders")]
		[SerializeField]
		private RectTransform lobbiesHolder;

		[SerializeField]
		private RectTransform inGameFriendsHolder;

		[SerializeField]
		private RectTransform onlineFriendsHolder;

		[SerializeField]
		[Header("References")]
		private PlayerColors playerColors;

		[SerializeField]
		private About about;

		[SerializeField]
		private Rules rules;

		[SerializeField]
		private SettingSetsInterface settingsInterface;

		[SerializeField]
		private Store store;

		[SerializeField]
		private MatchmakingStatus matchmakingStatus;

		[SerializeField]
		private MatchmakingLobbyPreview matchmakingLobbyPreview;

		[SerializeField]
		private LocalVersion localVersion;

		[SerializeField]
		private Sound menuMusic;

		[SerializeField]
		private Label inGameFriendsLabel;

		[SerializeField]
		private Label onlineFriendsLabel;

		[SerializeField]
		private RectTransform quickMatchDailyReward;

		[SerializeField]
		private CustomGameMenu customGameMenu;

		[SerializeField]
		private ErrorPopup errorPopup;

		[SerializeField]
		[Header("Constants")]
		private UnityEngine.Color inGameFriendsColor;

		[SerializeField]
		private UnityEngine.Color onlineFriendsColor;

		private readonly Dictionary<SteamId, FriendLobby> lobbies = new Dictionary<SteamId, FriendLobby>();

		private readonly Dictionary<SteamId, FriendRowVisual> friendVisuals = new Dictionary<SteamId, FriendRowVisual>();

		private JoiningLobby? joiningLobbyOpt;

		private Matchmaking? matchmakingOpt;

		private readonly SemaphoreSlim lobbyQuerySemaphore = new SemaphoreSlim(1);

		private float lastUpdate;

		private const float UPDATE_PERIOD = 0.1f;

		private const float MATCHMAKING_QUERY_COOLDOWN = 1f;

		private const float MATCHMAKING_WAIT_PER_MISSING_PLAYER = 150f;

		private const float MATCHMAKING_START_PREPARE = 15f;

		private const float MATCHMAKING_START_TIMEOUT = 30f;

		public const int MAX_MATCHMAKING_PLAYERS = 8;

		public const int TARGET_MATCHMAKING_PLAYERS = 6;

		private const int VICTORY_REWARD_MIN_TURNS = 5;

		private List<SteamId> lobbiesToRemove = new List<SteamId>();

		private StatefulText<int> statefulInGameFriends;

		private StatefulText<int> statefulOnlineFriends;

		private readonly Dictionary<SteamId, float> nextLobbyRefresh = new Dictionary<SteamId, float>();

		// ---- rebuild-only helpers (not in the original layout) ----

		/// <summary>Quick-match label refresh and lobby refresh delay after a data change (original 0.4 s).</summary>
		private const float PLAYERS_SEARCHING_PERIOD = 0.4f;

		/// <summary>Minimum delay between two Lobby.Refresh() requests of a listed lobby (original 3 s).</summary>
		private const float LOBBY_REFRESH_PERIOD = 3f;

		/// <summary>CreateLobbyAsync size for quick matches; MaxMembers is set to 8 once owned (original).</summary>
		private const int MATCHMAKING_CREATE_MAX_MEMBERS = 100;

		private const int CUSTOM_CREATE_MAX_MEMBERS = 12;

		/// <summary>Steam inventory definition id of gold.</summary>
		private const int GOLD_DEFINITION_ID = 11001;

		private const string DISCORD_URL = "https://discord.gg/HPNj4htdKd";

		private const string STEAM_STORE_URL = "https://store.steampowered.com/app/1501690?utm_source=main-menu";

		private const string FRIENDS_OVERLAY = "friends";

		private static readonly Task<InventoryResult?> NoInventory = Task.FromResult<InventoryResult?>(null);

		private static readonly Task<bool> RejectedClient = Task.FromResult(false);

		private static readonly Func<SteamId, Task<bool>> RejectClient = _ => RejectedClient;

		private static readonly Func<ulong, byte[], Task<PlayerInventory>> LoadLobbyPlayerInventory = LoadLobbyPlayerInventoryAsync;

		private static readonly Action<GameState> InitSolo = InitSoloGame;

		private readonly List<FriendLobby> lobbyBuffer = new List<FriendLobby>(16);

		private readonly List<LobbyVisual.Member> membersBuffer = new List<LobbyVisual.Member>(LobbyProtocol.CUSTOM_MAX_MEMBERS);

		private readonly List<ulong> playerIdsBuffer = new List<ulong>(LobbyProtocol.CUSTOM_MAX_MEMBERS);

		private Action<Friend> onPersonaStateChange;

		private Action<Lobby, SteamId> onGameLobbyJoinRequested;

		private Action<Friend, string> onGameRichPresenceJoinRequested;

		private Action<Lobby> onLobbyDataChanged;

		private StructuredText quickMatchText;

		private StructuredText quickMatchInQueueText;

		private StructuredText quickMatchStopText;

		// ---- Unity ----

		protected void Awake()
		{
			Debug.Log("Main Menu.");
			if (!FiveTime.Initialized)
				FiveTime.Initialize(LobbyProtocol.NtpHosts);

			Lobby? previous = new Friend(SteamClient.SteamId).GameInfo?.Lobby;
			if (previous.HasValue)
			{
				Debug.Log(string.Format("Was in Lobby {0:X}, leaving.", previous.Value.Id.Value));
				previous.Value.Leave();
			}

			SteamNetworkingUtils.InitRelayNetworkAccess();
			SteamInventory.LoadItemDefinitions();
			_ = SteamInventory.GetAllItemsAsync();

			onPersonaStateChange = UpdateFriend;
			onGameLobbyJoinRequested = OnGameLobbyJoinRequested;
			onGameRichPresenceJoinRequested = OnGameRichPresenceJoinRequested;
			onLobbyDataChanged = OnLobbyRefresh;

			quickMatchText = new StructuredText($"{ITextElement.L("main-menu.left-buttons.quick-match")}");
			quickMatchInQueueText = new StructuredText($"{ITextElement.L("main-menu.left-buttons.quick-match")}\n<size=50%>({ITextElement.L("main-menu.left-buttons.quick-match.players-in-queue")})</size>");
			quickMatchStopText = new StructuredText($"{ITextElement.L("main-menu.left-buttons.quick-match")}\n<size=50%>({ITextElement.L("main-menu.left-buttons.quick-match.stop")})</size>");

			soloButton.onClick += LoadSolo;
			matchmakingButton.onClick += ToggleMatchmaking;
			customGameMenu.OnCreate += CreateCustomLobby;
			customGameMenu.OnJoinFriend += OpenFriendsOverlay;
			customGameMenu.OnJoinCode += JoinByCode;
			customGameButton.onClick += ToggleCustomGameMenu;
			discordButton.onClick += OpenDiscord;
			steamButton.onClick += OpenSteamStore;
			aboutButton.onClick += about.Toggle;
			settingsButton.onClick += settingsInterface.Toggle;
			rulesButton.onClick += rules.Toggle;
			rulesButtonLeft.onClick += rules.Toggle;
			storeButton.onClick += store.Toggle;
			exitButton.onClick += Application.Quit;

			AwakeFriends();
		}

		protected void Start()
		{
			// Built-in mods: the game's data exists from here on (raised once per run).
			DiceKingdoms.Mods.ModHost.RaiseGameDataLoaded();
			SetMenuRichPresence();
			menuScene = SceneManager.GetActiveScene().name;
			CheckManualDrops();
			if (AudioSources.instance != null)
				AudioSources.instance.Play(menuMusic, null);
		}

		protected void OnEnable()
		{
			StartCoroutine(UpdatePlayersSearchingRoutine());
			OnEnableFriends();
		}

		protected void OnDisable()
		{
			OnDisableFriends();
		}

		protected void Update()
		{
			bool idle = !matchmakingOpt.HasValue && !joiningLobbyOpt.HasValue;
			soloButton.Interactable = idle;
			// While searching the button stays clickable to cancel.
			matchmakingButton.Interactable = matchmakingOpt.HasValue || (!joiningLobbyOpt.HasValue && !SteamworksInit.IsSteamAndDemo);
			customGameButton.Interactable = idle;
			if (customGameMenu.gameObject.activeSelf && !customGameButton.Interactable)
				customGameMenu.gameObject.SetActive(false);

			if (lastUpdate + UPDATE_PERIOD <= Time.time)
			{
				lastUpdate = Time.time;
				UpdateFriends();

				if (matchmakingOpt.HasValue)
				{
					Matchmaking matchmaking = matchmakingOpt.Value;
					UpdateMatchmaking(ref matchmaking);
					if (matchmakingOpt.HasValue)
						matchmakingOpt = matchmaking;
				}

				if (joiningLobbyOpt.HasValue)
				{
					JoiningLobby joining = joiningLobbyOpt.Value;
					UpdateJoiningLobby(ref joining);
					if (joiningLobbyOpt.HasValue)
						joiningLobbyOpt = joining;
				}
			}

			foreach (FriendLobby friendLobby in lobbies.Values)
			{
				bool stillIdle = !matchmakingOpt.HasValue && !joiningLobbyOpt.HasValue;
				friendLobby.visual.Joinable = stillIdle && friendLobby.visual.Joinable;
			}
		}

		// ---- keep-alive ----

		private static string EncodeKeepAlive() => LobbyProtocol.EncodeKeepAlive();

		private static bool DecodeKeepAlive(string encodedKeepAlive) => LobbyProtocol.DecodeKeepAlive(encodedKeepAlive);

		// ---- lobby queries ----

		/// <summary>Steam lobby list requests are serialized (one at a time).</summary>
		private async Task<Lobby[]> StartLobbyQuery(LobbyQuery query)
		{
			await lobbyQuerySemaphore.WaitAsync();
			try
			{
				return await query.RequestAsync();
			}
			finally
			{
				lobbyQuerySemaphore.Release();
			}
		}

		private Task<Lobby[]> StartMatchmakingLobbiesQuery()
		{
			LobbyQuery query = SteamMatchmaking.LobbyList.FilterDistanceWorldwide()
				.WithKeyValue(LobbyConsts.VERSION, localVersion.Version.Render)
				.WithKeyValue(LobbyConsts.MATCHMAKING, bool.TrueString)
				.WithKeyValue(LobbyConsts.PROGRESS, LobbyConsts.PROGRESS_PREPARING);
			return StartLobbyQuery(query);
		}

		/// <summary>
		/// Once: rejoin lobbies that list this player as "member" (running games). Then every 0.4 s: quick-match label
		/// (searching players exist / stop).
		/// </summary>
		private IEnumerator UpdatePlayersSearchingRoutine()
		{
			yield return null;
			Task<Lobby[]> query = StartLobbyQuery(SteamMatchmaking.LobbyList.FilterDistanceWorldwide()
				.WithKeyValue(LobbyConsts.PlayerKey(SteamClient.SteamId), LobbyConsts.PLAYER_VALUE));
			while (isActiveAndEnabled)
			{
				if (query.IsCompleted)
				{
					Lobby[] found = query.Result;
					if (found != null)
					{
						for (int i = 0; i < found.Length; i++)
						{
							Debug.Log(string.Format("Found self matchmaking lobby {0}.", found[i].Id));
							UpdateLobby(found[i]);
						}
					}
					break;
				}
				yield return null;
			}

			WaitForSeconds wait = new WaitForSeconds(PLAYERS_SEARCHING_PERIOD);
			query = null;
			bool playersSearching = false;
			while (true)
			{
				yield return wait;
				if (!isActiveAndEnabled)
					yield break;

				if (!matchmakingOpt.HasValue)
				{
					query ??= StartMatchmakingLobbiesQuery();
					if (query.IsCompleted)
					{
						playersSearching = AnyAlive(query.Result);
						query = null;
					}
				}
				else
				{
					query = null;
					playersSearching = true;
				}

				matchmakingButton.label.SetText(matchmakingOpt.HasValue ? quickMatchStopText
					: playersSearching ? quickMatchInQueueText : quickMatchText);
			}
		}

		private static bool AnyAlive(Lobby[] found)
		{
			if (found == null)
				return false;
			for (int i = 0; i < found.Length; i++)
				if (Alive(found[i]))
					return true;
			return false;
		}

		private static bool Alive(Lobby lobby) => DecodeKeepAlive(lobby.GetData(LobbyConsts.KEEP_ALIVE));

		/// <summary>Members count twice, a dead keep-alive costs 100, own lobby wins ties.</summary>
		private static int Score(Lobby lobby)
		{
			int members = lobby.MemberCount;
			bool own = lobby.IsOwnedBy(SteamClient.SteamId);
			return (own ? 1 : 0) + members * 2 - (Alive(lobby) ? 0 : 100);
		}

		// ---- quick match ----

		/// <summary>
		/// Every 0.1 s while searching: status/preview, then (1 s cool-down between queries) pick the best alive lobby
		/// or create one; switch only to a strictly better lobby.
		/// </summary>
		private void UpdateMatchmaking(ref Matchmaking matchmaking)
		{
			int seconds = (int)(Time.time - matchmaking.StartTime);
			Lobby? current = joiningLobbyOpt.HasValue ? joiningLobbyOpt.Value.LobbyResult : null;
			matchmakingStatus.SetStatus(new MatchmakingStatus.Status(MatchmakingStatus.StatusKind.SEARCHING,
				current.HasValue ? current.Value.MemberCount : 1, seconds));
			matchmakingLobbyPreview.Lobby = current;

			if (matchmaking.Query == null)
			{
				if (matchmaking.CoolDownUntil.HasValue && Time.time < matchmaking.CoolDownUntil.Value)
					return;
				matchmaking.Query = StartMatchmakingLobbiesQuery();
			}
			if (!matchmaking.Query.IsCompleted)
				return;

			if (!matchmaking.Query.IsCompletedSuccessfully)
				Debug.LogWarning(string.Format("Failed refreshing matchmaking: {0}", matchmaking.Query.Exception));
			else
				PickMatchmakingLobby(matchmaking.Query.Result);

			matchmaking.Query = null;
			matchmaking.CoolDownUntil = Time.time + MATCHMAKING_QUERY_COOLDOWN;
		}

		private void PickMatchmakingLobby(Lobby[] found)
		{
			bool any = false;
			Lobby best = default;
			int bestScore = int.MinValue;
			if (found != null)
			{
				for (int i = 0; i < found.Length; i++)
				{
					if (!Alive(found[i]))
						continue;
					int score = Score(found[i]);
					if (!any || score > bestScore) // first of the highest scores (stable OrderByDescending)
					{
						any = true;
						best = found[i];
						bestScore = score;
					}
				}
			}

			Lobby? current = joiningLobbyOpt.HasValue ? joiningLobbyOpt.Value.LobbyResult : null;
			if (!any)
			{
				if (joiningLobbyOpt.HasValue && (!current.HasValue || Alive(current.Value)))
					return;
				StopJoiningLobby();
				StartJoiningLobby(new JoiningLobby(true, true, SteamMatchmaking.CreateLobbyAsync(MATCHMAKING_CREATE_MAX_MEMBERS)));
				return;
			}

			if (joiningLobbyOpt.HasValue && (!current.HasValue || Score(best) <= Score(current.Value)))
				return;
			StopJoiningLobby();
			StartJoiningLobby(new JoiningLobby(false, true, SteamMatchmaking.JoinLobbyAsync(best.Id)));
		}

		private void StartMatchmaking()
		{
			matchmakingOpt = new Matchmaking(Time.time);
			SetSearchingRichPresence();
		}

		private void StopMatchmaking()
		{
			matchmakingOpt = null;
			matchmakingStatus.SetStatus(new MatchmakingStatus.Status(MatchmakingStatus.StatusKind.STOPPED, 0, 0));
			matchmakingLobbyPreview.Lobby = null;
			SetMenuRichPresence();
		}

		private void ToggleMatchmaking()
		{
			// The joined quick-match lobby is left by UpdateJoiningLobby on its next pass.
			if (matchmakingOpt.HasValue)
				StopMatchmaking();
			else
				StartMatchmaking();
		}

		// ---- joining ----

		/// <summary>
		/// Every 0.1 s while joining: wait for lobby + inventory, validate, initialise a fresh owned lobby, then (custom)
		/// load the game scene, or (quick match) wait for a host consensus or the start conditions.
		/// </summary>
		private void UpdateJoiningLobby(ref JoiningLobby joiningLobby)
		{
			if (!joiningLobby.Lobby.IsCompleted || !joiningLobby.Inventory.IsCompleted)
				return;
			if (joiningLobby.IsMatchmaking && !matchmakingOpt.HasValue)
			{
				StopJoiningLobby();
				return;
			}
			if (!joiningLobby.Lobby.IsCompletedSuccessfully)
			{
				StopJoiningLobby(TaskError(joiningLobby.Lobby));
				return;
			}
			Lobby? lobbyOpt = joiningLobby.Lobby.Result;
			if (!lobbyOpt.HasValue)
			{
				StopJoiningLobby(LobbyProtocol.ERROR_LOBBY_NOT_FOUND);
				return;
			}
			Lobby lobby = lobbyOpt.Value;
			if (!joiningLobby.Inventory.IsCompletedSuccessfully)
			{
				StopJoiningLobby(LobbyProtocol.ERROR_INVENTORY_FAILED + TaskError(joiningLobby.Inventory));
				return;
			}
			InventoryResult? inventory = joiningLobby.Inventory.Result;
			if (!inventory.HasValue && !SteamworksInit.IsSteamAndDemo)
			{
				StopJoiningLobby(LobbyProtocol.ERROR_INVENTORY_NOT_FOUND);
				return;
			}

			Version version = localVersion.Version;
			if (!joiningLobby.IsOwner && !LobbyProtocol.VersionMatches(lobby, version, out string remoteVersion))
			{
				StopJoiningLobby(LobbyProtocol.VersionMismatch(version.Render, remoteVersion));
				return;
			}

			joiningLobby.IsOwner = lobby.IsOwnedBy(SteamClient.SteamId);
			if (!joiningLobby.Joined)
			{
				Debug.Log(string.Format("Joined Lobby {0:X}.", lobby.Id.Value));
				if (joiningLobby.IsOwner)
					LobbyProtocol.InitializeIfFresh(lobby, version, joiningLobby.IsMatchmaking);
				if (!joiningLobby.IsMatchmaking)
					SetInLobbyRichPresence(lobby);
				joiningLobby.Joined = true;
			}

			if (joiningLobby.IsMatchmaking)
			{
				if (joiningLobby.IsOwner)
					lobby.SetData(LobbyConsts.KEEP_ALIVE, EncodeKeepAlive());
				if (!LobbyProtocol.HostConsensus(lobby).HasValue)
				{
					if (!matchmakingOpt.HasValue)
					{
						StopJoiningLobby();
						return;
					}
					if (!joiningLobby.IsOwner || !ShouldStartMatchmakingLobby(lobby, matchmakingOpt.Value.StartTime))
						return;
				}
			}

			GameLink link = new GameLink(this, lobby, inventory, joiningLobby.IsMatchmaking, joiningLobby.IsOwner);
			LoadScene(gameScene, link.OnSceneLoaded);
		}

		/// <summary>Owner starts with 2+ members after (6 - members) * 150 s, or earlier when every member asked to start.</summary>
		private static bool ShouldStartMatchmakingLobby(Lobby lobby, float startTime)
		{
			int members = lobby.MemberCount;
			if (members < 2)
				return false;
			if (Time.time - startTime >= (TARGET_MATCHMAKING_PLAYERS - members) * MATCHMAKING_WAIT_PER_MISSING_PLAYER)
				return true;
			foreach (Friend member in lobby.Members)
				if (lobby.GetMemberData(member, LobbyConsts.MATCHMAKING_START_ANYWAYS) != bool.TrueString)
					return false;
			return true;
		}

		private static string TaskError(Task task) => task.Exception?.InnerException?.Message ?? LobbyProtocol.ERROR_CANCELED;

		private void StartJoiningLobby(JoiningLobby joiningLobby)
		{
			joiningLobbyOpt = joiningLobby;
		}

		private void StopJoiningLobby([CanBeNull] string error = null)
		{
			if (error != null)
			{
				Debug.LogError("Could not join lobby: " + error);
				errorPopup.Open(new StructuredText($"Could not join"), new StructuredText($"{error}"));
			}
			Lobby? lobby = joiningLobbyOpt.HasValue ? joiningLobbyOpt.Value.LobbyResult : null;
			if (lobby.HasValue)
			{
				Debug.Log(string.Format("Left   Lobby {0:X}.", lobby.Value.Id.Value));
				lobby.Value.Leave();
			}
			joiningLobbyOpt = null;
		}

		private void JoinLobby(SteamId lobbyId)
		{
			StartJoiningLobby(new JoiningLobby(false, false, SteamMatchmaking.JoinLobbyAsync(lobbyId), lobbyId));
		}

		private void CreateCustomLobby()
		{
			StartJoiningLobby(new JoiningLobby(true, false, SteamMatchmaking.CreateLobbyAsync(CUSTOM_CREATE_MAX_MEMBERS)));
		}

		private void JoinByCode(string code)
		{
			StartJoiningLobby(new JoiningLobby(false, false, FindAndJoin(code)));
		}

		private async Task<Lobby?> FindAndJoin(string code)
		{
			Lobby[] found = await StartLobbyQuery(SteamMatchmaking.LobbyList.FilterDistanceWorldwide()
				.WithKeyValue(LobbyConsts.LOBBY_CODE, code));
			Debug.Log(found);
			if (found == null || found.Length == 0)
				throw new ArgumentException("No lobby found with code `" + code + "`.");
			return await SteamMatchmaking.JoinLobbyAsync(found[0].Id);
		}

		// ---- scenes ----

		private sealed class SceneLoad
		{
			private readonly string sceneName;
			private readonly Action onLoad;
			private readonly UnityEngine.Events.UnityAction<Scene, LoadSceneMode> handler;

			public SceneLoad(string sceneName, Action onLoad)
			{
				this.sceneName = sceneName;
				this.onLoad = onLoad;
				handler = OnLoad;
			}

			public void Start()
			{
				SceneManager.sceneLoaded += handler;
				SceneManager.LoadScene(sceneName);
			}

			private void OnLoad(Scene scene, LoadSceneMode mode)
			{
				if (scene.name != sceneName)
					return;
				onLoad();
				SceneManager.sceneLoaded -= handler;
			}
		}

		private static void LoadScene(string sceneName, Action onLoad)
		{
			new SceneLoad(sceneName, onLoad).Start();
		}

		/// <summary>
		/// Lobby game in the game scene: hooks, scene hand-over to LobbySession,
		/// host lobby refresh and quick-match start.
		/// </summary>
		private sealed class GameLink
		{
			private readonly MainMenu menu;
			private Lobby lobby;
			private readonly InventoryResult? inventory;
			private readonly bool isMatchmaking;
			private readonly bool isOwner;
			private readonly string menuScene;
			private readonly List<LobbyProtocol.PlayerRow> rows = new List<LobbyProtocol.PlayerRow>(GameState.MAX_PLAYERS);

			private GameState gameState;
			private NetworkingManager networkingManager;
			private LobbySession session;

			public GameLink(MainMenu menu, Lobby lobby, InventoryResult? inventory, bool isMatchmaking, bool isOwner)
			{
				this.menu = menu;
				this.lobby = lobby;
				this.inventory = inventory;
				this.isMatchmaking = isMatchmaking;
				this.isOwner = isOwner;
				menuScene = menu.menuScene;
			}

			public void OnSceneLoaded()
			{
				networkingManager = UObject.FindFirstObjectByType<NetworkingManager>();
				gameState = UObject.FindFirstObjectByType<GameState>();
				SteamworksTransport transport = UObject.FindFirstObjectByType<SteamworksTransport>();
				WinInterface winInterface = UObject.FindFirstObjectByType<WinInterface>(FindObjectsInactive.Include);

				if (inventory.HasValue)
					networkingManager.NetworkConfig.ConnectionData = inventory.Value.Serialize();
				gameState.loadPlayerInventory = LoadLobbyPlayerInventory;
				gameState.onExit += OnExit;
				gameState.onEndGame += OnEndGame;
				gameState.onEnterPhase += OnEnterPhase;
				if (!SteamworksInit.IsSteamAndDemo)
					RegisterWinReward(winInterface, gameState);

				UObject.FindFirstObjectByType<StartGame>(FindObjectsInactive.Include).isMatchmaking = menu.matchmakingOpt.HasValue;
				if (!isMatchmaking)
					gameState.LobbySettings.lobbyCode.OnValueChanged += OnLobbyCodeChanged;

				session = new LobbySession(lobby, isMatchmaking, networkingManager, transport, gameState);
				session.HostingLobby += OnHostingLobby;
				session.HostStarted += OnHostStarted;
				session.Restored += OnRestored;
				networkingManager.StartCoroutine(session.LateInit(isOwner));
			}

			/// <summary>Runs before LobbySession's own exit handler (subscribed earlier), as in the original.</summary>
			private void OnExit(string errorOpt)
			{
				LobbyProtocol.ClearMember(lobby);
				if (lobby.IsOwnedBy(SteamClient.SteamId) && !gameState.GameStarted)
					lobby.SetData(LobbyConsts.PROGRESS, LobbyConsts.PROGRESS_ENDED);
				lobby.Leave();
				LoadScene(menuScene, () => ShowMenuError(new StructuredText($"Disconnected"), errorOpt));
			}

			private void OnEndGame()
			{
				if (lobby.IsOwnedBy(SteamClient.SteamId))
					lobby.SetData(LobbyConsts.PROGRESS, LobbyConsts.PROGRESS_ENDED);
			}

			private void OnEnterPhase()
			{
				SetInGameRichPresence(lobby.Id, isMatchmaking ? RichPresenceConsts.GAME_TYPE__QUICK_MATCH : RichPresenceConsts.GAME_TYPE__CUSTOM_GAME,
					gameState.TurnCounter, gameState.Players.Count);
			}

			private void OnLobbyCodeChanged(LobbySettings.LobbyCode code)
			{
				if (!code.enabled)
				{
					lobby.SetFriendsOnly();
					lobby.DeleteData(LobbyConsts.LOBBY_CODE);
					return;
				}
				lobby.SetPublic();
				lobby.SetData(LobbyConsts.LOBBY_CODE, code.value);
			}

			// ---- host ----

			/// <summary>Host of a lobby whose match has not started: refresh "players" every 0.1 s (original Routine).</summary>
			private void OnHostingLobby()
			{
				gameState.StartCoroutine(HostLobbyRoutine(Time.time));
			}

			private IEnumerator HostLobbyRoutine(float waitStartTime)
			{
				WaitForSeconds wait = new WaitForSeconds(UPDATE_PERIOD);
				while (!gameState.GameStarted)
				{
					yield return wait;
					LobbyProtocol.RefreshPlayers(lobby, Rows());
					if (menu.matchmakingOpt.HasValue)
						RefreshMatchmaking(waitStartTime);
				}
			}

			/// <summary>Quick-match host: start after 15 s once all members joined (or after 30 s); small lobbies may fill with AI.</summary>
			private void RefreshMatchmaking(float waitStartTime)
			{
				if (gameState.GameStarted || gameState.GameStarting || gameState.startGame)
					return;
				float waited = Time.time - waitStartTime;
				if (waited < MATCHMAKING_START_PREPARE)
					return;
				List<Player> players = gameState.Players;
				if (players.Count != lobby.MemberCount && waited < MATCHMAKING_START_TIMEOUT)
					return;

				gameState.startGame = true;
				int fillAi = 0;
				for (int i = 0; i < players.Count; i++)
					if (lobby.GetMemberData(new Friend(players[i].InitialOwnerId), LobbyConsts.MATCHMAKING_FILL_AI) == bool.TrueString)
						fillAi++;
				if (players.Count > 3 || fillAi < (players.Count + 1) / 2)
					return;
				while (players.Count < TARGET_MATCHMAKING_PLAYERS)
					gameState.AddAI();
			}

			private void OnHostStarted()
			{
				LobbyProtocol.MarkStarted(lobby, Rows());
			}

			private void OnRestored()
			{
				List<Player> players = gameState.Players;
				Player self = null;
				for (int i = 0; i < players.Count; i++)
				{
					if (players[i].IsInitialOwner)
					{
						self = players[i];
						break;
					}
				}
				gameState.log.AddMessage($"{self} reloaded snapshot.");
			}

			private List<LobbyProtocol.PlayerRow> Rows()
			{
				rows.Clear();
				List<Player> players = gameState.Players;
				for (int i = 0; i < players.Count; i++)
				{
					Player player = players[i];
					rows.Add(new LobbyProtocol.PlayerRow(player.IsAI, player.UserName, player.InitialOwnerId));
				}
				return rows;
			}
		}

		/// <summary>GameState.loadPlayerInventory for lobby games: the joining player's serialized Steam inventory.</summary>
		private static async Task<PlayerInventory> LoadLobbyPlayerInventoryAsync(ulong clientId, byte[] data)
		{
			if (SteamworksInit.IsSteamAndDemo)
				return PlayerInventory.FALLBACK;
			InventoryResult result = (await SteamInventory.DeserializeAsync(data)).Value;
			if (result.Expired)
				throw new Exception("Expired.");
			if (!result.BelongsTo(clientId))
				throw new Exception("Inventory belongs to someone else.");
			// The joiner's signed inventory is still checked like the original (expired / someone else's -> refused), but
			// every built-in civilization is free in the rebuild (PlayerInventory.ALL).
			return PlayerInventory.ALL;
		}

		private static void ShowMenuError(StructuredText title, [CanBeNull] string errorOpt)
		{
			if (errorOpt == null)
				return;
			UObject.FindFirstObjectByType<ErrorPopup>(FindObjectsInactive.Include).Open(title, new StructuredText($"{errorOpt}"));
		}

		// ---- win reward ----

		private sealed class WinReward
		{
			private readonly GameState gameState;
			private readonly WinInterface winInterface;

			public WinReward(GameState gameState, WinInterface winInterface)
			{
				this.gameState = gameState;
				this.winInterface = winInterface;
			}

			public async void OnPlayAnimation(WinPhase.WinState winState)
			{
				if (gameState.TurnCounter < VICTORY_REWARD_MIN_TURNS || !Team.Same(winState.winner, Player.LocalPlayer))
					return;
				InventoryDef[] drops = await SteamItemManualDrop.GetEligible(SteamItemManualDrop.DropWhen.QUICK_MATCH_VICTORY);
				int goldBefore = CountOwnedGold();
				for (int i = 0; i < drops.Length; i++)
					await SteamInventory.AddPromoItemAsync(drops[i].Id);
				int gained = CountOwnedGold() - goldBefore;
				if (gained > 0)
					winInterface.GoldGained = gained;
			}
		}

		/// <summary>Victory drop (quick-match daily reward) once the win animation plays, after at least 5 turns.</summary>
		private static void RegisterWinReward(WinInterface winInterface, GameState gameState)
		{
			winInterface.OnPlayAnimation += new WinReward(gameState, winInterface).OnPlayAnimation;
		}

		private static int CountOwnedGold()
		{
			InventoryItem[] items = SteamInventory.Items;
			if (items == null)
				return 0;
			int gold = 0;
			for (int i = 0; i < items.Length; i++)
				if (items[i].DefId.Value == GOLD_DEFINITION_ID)
					gold += items[i].Quantity;
			return gold;
		}

		/// <summary>Start-of-menu drops (granted at once) and the daily quick-match reward badge with its gold amount.</summary>
		private async void CheckManualDrops()
		{
			quickMatchDailyReward.gameObject.SetActive(false);
			InventoryDef[] startDrops = await SteamItemManualDrop.GetEligible(SteamItemManualDrop.DropWhen.GAME_START);
			for (int i = 0; i < startDrops.Length; i++)
				await SteamInventory.AddPromoItemAsync(startDrops[i].Id);

			InventoryDef[] victoryDrops = await SteamItemManualDrop.GetEligible(SteamItemManualDrop.DropWhen.QUICK_MATCH_VICTORY);
			if (quickMatchDailyReward == null)
				return;
			int gold = 0;
			for (int i = 0; i < victoryDrops.Length; i++)
			{
				InventoryRecipe.Ingredient[] ingredients = ResolveBundle(victoryDrops[i]);
				for (int j = 0; j < ingredients.Length; j++)
					if (ingredients[j].DefinitionId == GOLD_DEFINITION_ID)
						gold += ingredients[j].Count;
			}
			quickMatchDailyReward.gameObject.SetActive(victoryDrops.Length != 0);
			quickMatchDailyReward.GetComponent<HasToolTip>().text = new StructuredText(
				$"{ITextElement.L("main-menu.left-buttons.daily-reward", new ITextElement.Integer { value = gold })}");
		}

		/// <summary>
		/// Item definitions a definition grants: a "bundle" expands recursively ("id" or "idxN", ';'-separated,
		/// counts multiplied), anything else is itself once. Same as the original's InventoryDef.ResolveBundle.
		/// </summary>
		private static InventoryRecipe.Ingredient[] ResolveBundle(InventoryDef definition)
		{
			string type = definition.GetProperty("type");
			if (type == "generator")
				throw new Exception("Generator is not supported.");
			if (type != "bundle")
				return new[] { new InventoryRecipe.Ingredient { DefinitionId = definition.Id, Definition = definition, Count = 1 } };

			string bundle = definition.GetProperty("bundle");
			if (string.IsNullOrEmpty(bundle))
				throw new Exception("Empty bundle");
			List<InventoryRecipe.Ingredient> resolved = new List<InventoryRecipe.Ingredient>();
			foreach (string part in bundle.Split(';'))
			{
				InventoryRecipe.Ingredient entry = ParseIngredient(part);
				InventoryRecipe.Ingredient[] inner = ResolveBundle(entry.Definition);
				for (int i = 0; i < inner.Length; i++)
				{
					InventoryRecipe.Ingredient item = inner[i];
					item.Count *= entry.Count;
					resolved.Add(item);
				}
			}
			return resolved.ToArray();
		}

		/// <summary>Facepunch's Ingredient.FromString (internal there): "id" or "idxcount".</summary>
		private static InventoryRecipe.Ingredient ParseIngredient(string part)
		{
			InventoryRecipe.Ingredient ingredient = new InventoryRecipe.Ingredient { Count = 1 };
			try
			{
				int x = part.IndexOf('x');
				if (x >= 0)
				{
					if (int.TryParse(part.Substring(x + 1), out int count))
						ingredient.Count = count;
					part = part.Substring(0, x);
				}
				ingredient.DefinitionId = int.Parse(part);
				ingredient.Definition = SteamInventory.FindDefinition(ingredient.DefinitionId);
			}
			catch (Exception)
			{
				// Same as Facepunch: a malformed entry keeps what was parsed.
			}
			return ingredient;
		}

		// ---- friends and listed lobbies ----

		private void AwakeFriends()
		{
			statefulInGameFriends = new StatefulText<int>(0, RenderInGameFriends);
			statefulOnlineFriends = new StatefulText<int>(0, RenderOnlineFriends);
			statefulInGameFriends.Bind(inGameFriendsLabel);
			statefulOnlineFriends.Bind(onlineFriendsLabel);
		}

		private StructuredText RenderInGameFriends(int count) => new StructuredText(
			$"{ITextElement.L("main-menu.friends.in-game")} <size=80%>{new ITextElement.IStyle.IColor.Start { color = inGameFriendsColor }}({count})</size>");

		private StructuredText RenderOnlineFriends(int count) => new StructuredText(
			$"{ITextElement.L("main-menu.friends.online")} <size=80%>{new ITextElement.IStyle.IColor.Start { color = onlineFriendsColor }}({count})</size>");

		private void OnEnableFriends()
		{
			SteamFriends.OnPersonaStateChange += onPersonaStateChange;
			SteamFriends.OnGameLobbyJoinRequested += onGameLobbyJoinRequested;
			SteamFriends.OnGameRichPresenceJoinRequested += onGameRichPresenceJoinRequested;
			SteamMatchmaking.OnLobbyDataChanged += onLobbyDataChanged;
			foreach (Friend friend in SteamFriends.GetFriends())
				UpdateFriend(friend);
		}

		private void OnDisableFriends()
		{
			SteamFriends.OnPersonaStateChange -= onPersonaStateChange;
			SteamFriends.OnGameLobbyJoinRequested -= onGameLobbyJoinRequested;
			SteamFriends.OnGameRichPresenceJoinRequested -= onGameRichPresenceJoinRequested;
			SteamMatchmaking.OnLobbyDataChanged -= onLobbyDataChanged;
		}

		/// <summary>
		/// Friend row (in-game / online, sorted by name) unless the friend is shown inside a listed lobby; a friend in an
		/// unknown lobby makes that lobby listed. A change of our own state refreshes every friend.
		/// </summary>
		private void UpdateFriend(Friend friend)
		{
			if (friend.Id == SteamClient.SteamId)
			{
				foreach (Friend other in SteamFriends.GetFriends())
					UpdateFriend(other);
				return;
			}

			if (friend.IsPlayingThisGame)
			{
				Lobby? friendLobby = friend.GameInfo?.Lobby;
				if (friendLobby.HasValue && !lobbies.ContainsKey(friendLobby.Value.Id))
					UpdateLobby(friendLobby.Value);
			}

			if (new Friend(SteamClient.SteamId).State != FriendState.Offline && friend.IsOnline && !IsInListedLobby(friend.Id))
			{
				RectTransform holder = friend.IsPlayingThisGame ? inGameFriendsHolder : onlineFriendsHolder;
				if (friendVisuals.TryGetValue(friend.Id, out FriendRowVisual row))
				{
					if (row.transform.parent == holder)
						return;
				}
				else
				{
					row = Instantiate(friendRowVisualPrefab, holder);
					friendVisuals[friend.Id] = row;
					row.name = friend.Name;
					row.FriendId = friend.Id;
				}

				string friendName = friend.Name;
				int index = 0;
				for (int count = holder.childCount; index < count; index++)
					if (string.Compare(holder.GetChild(index).name, friendName, StringComparison.OrdinalIgnoreCase) > 0)
						break;
				row.transform.SetParent(holder);
				row.transform.SetSiblingIndex(index);
				return;
			}

			if (friendVisuals.TryGetValue(friend.Id, out FriendRowVisual removed))
			{
				Destroy(removed.gameObject);
				friendVisuals.Remove(friend.Id);
			}
		}

		private bool IsInListedLobby(SteamId steamId)
		{
			foreach (FriendLobby friendLobby in lobbies.Values)
			{
				List<LobbyVisual.Member> members = friendLobby.members;
				for (int i = 0; i < members.Count; i++)
					if (members[i].playerSteamId == steamId)
						return true;
			}
			return false;
		}

		private void OnLobbyRefresh(Lobby lobby)
		{
			nextLobbyRefresh[lobby.Id] = Time.unscaledTime + PLAYERS_SEARCHING_PERIOD;
			if (MiscCommands.DebugLobbies)
				Debug.Log(string.Format("Refres Lobby {0:X}.", lobby.Id.Value));
			UpdateLobby(lobby);
		}

		/// <summary>
		/// Listed lobby: preparing lobbies whose owner is inside and alive, or running lobbies we are a member of
		/// (rejoin). Others are flagged for removal.
		/// </summary>
		private void UpdateLobby(Lobby lobby)
		{
			SteamId id = lobby.Id;
			float now = Time.unscaledTime;
			if (!nextLobbyRefresh.TryGetValue(id, out float next) || next <= now)
			{
				lobby.Refresh();
				nextLobbyRefresh[id] = now + LOBBY_REFRESH_PERIOD;
			}

			string progress = lobby.GetData(LobbyConsts.PROGRESS);
			bool preparing = progress == LobbyConsts.PROGRESS_PREPARING;
			bool running = progress == LobbyConsts.PROGRESS_RUNNING;
			bool ended = progress == LobbyConsts.PROGRESS_ENDED;
			bool visible;
			if (preparing || running)
			{
				if (ended || !DecodeKeepAlive(lobby.GetData(LobbyConsts.KEEP_ALIVE)))
				{
					visible = false;
				}
				else if (preparing)
				{
					Lobby? ownerLobby = lobby.Owner.GameInfo?.Lobby;
					visible = ownerLobby.HasValue && ownerLobby.Value.Id == id;
				}
				else
				{
					visible = true;
				}
			}
			else if (ended)
			{
				visible = false;
			}
			else
			{
				return;
			}

			if (MiscCommands.DebugLobbies)
				Debug.Log(string.Format("Update Lobby {0:X} - progress={1} alive={2}.", id.Value, progress, visible));

			ParseMembers(lobby.GetData(LobbyConsts.PLAYERS), membersBuffer, playerIdsBuffer);
			bool isMember = playerIdsBuffer.Contains(SteamClient.SteamId);

			if (!visible || (!preparing && !(running && isMember)))
			{
				if (lobbies.TryGetValue(id, out FriendLobby hidden))
					hidden.toRemove = true;
				return;
			}

			if (!lobbies.TryGetValue(id, out FriendLobby friendLobby))
			{
				LobbyVisual visual = Instantiate(lobbyVisualPrefab, lobbiesHolder);
				visual.onJoin += () => JoinLobby(id);
				friendLobby = new FriendLobby(lobby, visual);
				lobbies[id] = friendLobby;
			}

			friendLobby.members.Clear();
			friendLobby.members.AddRange(membersBuffer);
			LobbyVisual lobbyVisual = friendLobby.visual;
			lobbyVisual.SetMembers(friendLobby.members);

			bool joinable = false;
			if (!joiningLobbyOpt.HasValue && !matchmakingOpt.HasValue && lobby.GetData(LobbyConsts.VERSION) == localVersion.Version.Render)
				joinable = preparing ? isMember || lobby.MemberCount < lobby.MaxMembers : isMember;
			lobbyVisual.Joinable = joinable;
			lobbyVisual.Joining = joiningLobbyOpt.HasValue && joiningLobbyOpt.Value.LobbyId.HasValue && joiningLobbyOpt.Value.LobbyId.Value == id;

			List<LobbyVisual.Member> members = friendLobby.members;
			for (int i = 0; i < members.Count; i++)
			{
				SteamId memberId = members[i].playerSteamId;
				if (memberId.IsValid && friendVisuals.ContainsKey(memberId))
					UpdateFriend(new Friend(memberId));
			}
		}

		/// <summary>"players" lines: "AI&lt;name&gt;" or "P&lt;steamId&gt;".</summary>
		private static void ParseMembers(string players, List<LobbyVisual.Member> members, List<ulong> playerIds)
		{
			members.Clear();
			playerIds.Clear();
			if (string.IsNullOrEmpty(players))
				return;
			int start = 0;
			while (start <= players.Length)
			{
				int end = players.IndexOf('\n', start);
				if (end < 0)
					end = players.Length;
				ReadOnlySpan<char> line = players.AsSpan(start, end - start);
				if (line.StartsWith(LobbyConsts.PLAYERS_AI.AsSpan(), StringComparison.Ordinal))
				{
					members.Add(new LobbyVisual.Member { aiName = line.Slice(LobbyConsts.PLAYERS_AI.Length).ToString() });
				}
				else if (line.StartsWith(LobbyConsts.PLAYERS_PLAYER.AsSpan(), StringComparison.Ordinal))
				{
					ulong steamId = ulong.Parse(line.Slice(LobbyConsts.PLAYERS_PLAYER.Length), NumberStyles.Integer, CultureInfo.CurrentCulture);
					playerIds.Add(steamId);
					members.Add(new LobbyVisual.Member { playerSteamId = steamId });
				}
				start = end + 1;
			}
		}

		/// <summary>Every 0.1 s: refresh listed lobbies, drop flagged ones (and refresh their members' rows), update counters.</summary>
		private void UpdateFriends()
		{
			lobbiesToRemove.Clear();
			lobbyBuffer.Clear();
			lobbyBuffer.AddRange(lobbies.Values);
			for (int i = 0; i < lobbyBuffer.Count; i++)
			{
				FriendLobby friendLobby = lobbyBuffer[i];
				UpdateLobby(friendLobby.lobby);
				if (!friendLobby.toRemove)
					continue;
				lobbiesToRemove.Add(friendLobby.lobby.Id);
				Destroy(friendLobby.visual.gameObject);
				List<LobbyVisual.Member> members = friendLobby.members;
				for (int j = 0; j < members.Count; j++)
					if (members[j].playerSteamId.IsValid)
						UpdateFriend(new Friend(members[j].playerSteamId));
			}
			lobbyBuffer.Clear();
			for (int i = 0; i < lobbiesToRemove.Count; i++)
				lobbies.Remove(lobbiesToRemove[i]);
			lobbiesToRemove.Clear();

			statefulInGameFriends.State = inGameFriendsHolder.childCount;
			statefulOnlineFriends.State = onlineFriendsHolder.childCount;
		}

		private void OnGameLobbyJoinRequested(Lobby lobby, SteamId steamId)
		{
			JoinLobby(lobby.Id);
		}

		private void OnGameRichPresenceJoinRequested(Friend friend, string lobbyIdStr)
		{
			if (ulong.TryParse(lobbyIdStr, out ulong lobbyId))
				JoinLobby(lobbyId);
		}

		// ---- rich presence ----

		private static void SetMenuRichPresence() =>
			SetRichPresence(null, RichPresenceConsts.STATUS_MAIN_MENU, null, null, null, null);

		private static void SetInLobbyRichPresence(Lobby lobby) => LobbyProtocol.SetInLobbyRichPresence(lobby);

		private static void SetSearchingRichPresence() =>
			SetRichPresence(null, RichPresenceConsts.STATUS_SEARCHING, null, null, null, null);

		private static void SetInGameRichPresence(SteamId lobbyId, string gameType, int turn, int? lobbySize)
		{
			string id = lobbyId.IsValid ? lobbyId.Value.ToString() : null;
			SetRichPresence(id, RichPresenceConsts.STATUS_IN_GAME, gameType, turn.ToString(), id, lobbySize?.ToString());
		}

		private static void SetRichPresence(string connect, string status, string gameType, string turn, string group, string groupSize) =>
			LobbyProtocol.SetRichPresence(connect, status, gameType, turn, group, groupSize);

		public static StructuredText RenderRichPresenceStatus(string status, string gameType, string turn)
		{
			switch (status)
			{
				case RichPresenceConsts.STATUS_MAIN_MENU:
					return new StructuredText($"{ITextElement.L("friend.rich-presence.main-menu")}");
				case RichPresenceConsts.STATUS_SEARCHING:
					return new StructuredText($"{ITextElement.L("friend.rich-presence.searching")}");
				case RichPresenceConsts.STATUS_IN_LOBBY:
					return new StructuredText($"{ITextElement.L("friend.rich-presence.in-lobby")}");
				case RichPresenceConsts.STATUS_IN_GAME:
					return new StructuredText(
						$"{ITextElement.L("friend.rich-presence.in-game.game-type." + gameType)} - {ITextElement.L("friend.rich-presence.in-game.turn")} {turn}");
				default:
					return new StructuredText($"Dice Kingdoms");
			}
		}

		public static StructuredText RenderRichPresenceStatus(Friend friend) => RenderRichPresenceStatus(
			friend.GetRichPresence(RichPresenceConsts.STATUS),
			friend.GetRichPresence(RichPresenceConsts.GAME_TYPE),
			friend.GetRichPresence(RichPresenceConsts.TURN));

		// ---- solo ----

		/// <summary>Local game (solo): the game scene runs as a host that rejects every client.</summary>
		private sealed class SoloGame
		{
			private static readonly Task<PlayerInventory> AllCivilizations = Task.FromResult(PlayerInventory.ALL);
			private static readonly Task<PlayerInventory> DemoInventory = Task.FromResult(PlayerInventory.FALLBACK);

			private readonly Action<GameState> init;
			private readonly string menuScene;

			private NetworkingManager networkingManager;
			private SteamworksTransport transport;
			private GameState gameState;

			public SoloGame(Action<GameState> init, string menuScene)
			{
				this.init = init;
				this.menuScene = menuScene;
			}

			public void OnSceneLoaded()
			{
				networkingManager = UObject.FindFirstObjectByType<NetworkingManager>();
				gameState = UObject.FindFirstObjectByType<GameState>();
				transport = UObject.FindFirstObjectByType<SteamworksTransport>();
				WinInterface winInterface = UObject.FindFirstObjectByType<WinInterface>(FindObjectsInactive.Include);

				gameState.loadPlayerInventory = LoadInventory;
				if (!SteamworksInit.IsSteamAndDemo)
					RegisterWinReward(winInterface, gameState);
				gameState.onExit += OnExit;
				networkingManager.StartCoroutine(LateInit());
			}

			// Original: the Steam inventory's civilizations; rebuild: every built-in civilization is free (PlayerInventory.ALL).
			private static Task<PlayerInventory> LoadInventory(ulong clientId, byte[] data) =>
				SteamworksInit.IsSteamAndDemo ? DemoInventory : AllCivilizations;

			private void OnExit(string errorOpt)
			{
				LoadScene(menuScene, () => ShowMenuError(new StructuredText($"Error"), errorOpt));
			}

			private IEnumerator LateInit()
			{
				WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
				yield return endOfFrame;
				transport.acceptClientAsync = RejectClient;
				networkingManager.StartHost();
				while (Player.LocalPlayer == null)
					yield return endOfFrame;
				init(gameState);
			}
		}

		/// <summary>In-game rich presence of a local game, refreshed on each phase.</summary>
		private sealed class LocalPresence
		{
			private readonly GameState gameState;
			private readonly string gameType;

			public LocalPresence(GameState gameState, string gameType)
			{
				this.gameState = gameState;
				this.gameType = gameType;
			}

			public void OnEnterPhase() => SetInGameRichPresence(default, gameType, gameState.TurnCounter, null);
		}

		private void DoLoadSolo(Action<GameState> init)
		{
			LoadScene(gameScene, new SoloGame(init, menuScene).OnSceneLoaded);
		}

		private void LoadSolo()
		{
			DoLoadSolo(InitSolo);
		}

		private static void InitSoloGame(GameState gameState)
		{
			UObject.FindFirstObjectByType<StartGame>(FindObjectsInactive.Include).isSolo = true;
			gameState.onEnterPhase += new LocalPresence(gameState, RichPresenceConsts.GAME_TYPE__SOLO).OnEnterPhase;
		}

		// ---- menu buttons ----

		private void ToggleCustomGameMenu()
		{
			if (customGameMenu.gameObject.activeSelf)
				customGameMenu.Close();
			else
				customGameMenu.Open();
		}

		private static void OpenFriendsOverlay() => SteamFriends.OpenOverlay(FRIENDS_OVERLAY);

		private static void OpenDiscord() => Application.OpenURL(DISCORD_URL);

		private static void OpenSteamStore() => Application.OpenURL(STEAM_STORE_URL);
	}
}
