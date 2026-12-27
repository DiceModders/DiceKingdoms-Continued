using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta.Networking;
using DiceKingdoms.Network;
using JetBrains.Annotations;
using MLAPI;
using MLAPI.Messaging;
using MLAPI.NetworkedVar;
using MLAPI.NetworkedVar.Collections;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using Utility;
using Utility.Steamworks;

namespace DiceKingdoms.Game
{
	public class GameState : NetworkedBehaviour, ILobbyGame
	{
		/// <summary>Islands in player order (players[i].Island); empty until the islands are spawned.</summary>
		public readonly struct IslandCollection : IReadOnlyList<Island>, IEnumerable<Island>, IEnumerable, IReadOnlyCollection<Island>
		{
			public struct Enumerator : IEnumerator<Island>, IEnumerator, IDisposable
			{
				private int current;

				private readonly IslandCollection collection;

				public Island Current => collection.gameState.players[current].Island;

				object IEnumerator.Current => Current;

				public Enumerator(IslandCollection collection)
				{
					current = -1;
					this.collection = collection;
				}

				public bool MoveNext()
				{
					return ++current < collection.Count;
				}

				public void Reset()
				{
					current = -1;
				}

				public void Dispose()
				{
				}
			}

			private readonly GameState gameState;

			public int Count => gameState.islandsSpawned ? gameState.players.Count : 0;

			public Island this[int index] => gameState.players[index].Island;

			public IslandCollection(GameState gameState)
			{
				this.gameState = gameState;
			}

			// Checks GameStarted (not islandsSpawned), as in the original.
			public int IndexOf(Island island)
			{
				return gameState.GameStarted ? gameState.players.IndexOf(island.Owner) : -1;
			}

			public Island Find(Func<Island, bool> predicate)
			{
				for (int i = 0, count = Count; i < count; i++)
				{
					Island island = this[i];
					if (predicate(island))
					{
						return island;
					}
				}
				return null;
			}

			IEnumerator<Island> IEnumerable<Island>.GetEnumerator()
			{
				return GetEnumerator();
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return GetEnumerator();
			}

			public Enumerator GetEnumerator()
			{
				return new Enumerator(this);
			}
		}

		public const int MAX_PLAYERS = 12;

		// SpawnIslands constants (bit-exact with the original).
		private const int GeneratedIslandCount = 256;
		private const float IslandSpacingStep = 0.001f;
		private const float LayoutAspect = 16f / 9f;
		private const float Sqrt2 = 1.4142135f;

		// WantToQuit: delay between leaving the session and quitting.
		private const float QuitDelay = 0.1f;

		private static readonly Player.AIState.AIStrategy[] AIStrategies =
			(Player.AIState.AIStrategy[])Enum.GetValues(typeof(Player.AIState.AIStrategy));

		private static readonly Comparison<float2> CompareAngle = (a, b) => Angle(a).CompareTo(Angle(b));

		[Header("Prefabs")]
		[SerializeField]
		private Player playerPrefab;

		[SerializeField]
		private Island islandPrefab;

		[Header("Holders")]
		[SerializeField]
		private Transform playersHolder;

		[SerializeField]
		private Transform islandsHolder;

		[Header("References")]
		public SnapshotStore snapshotStore;

		public AIPlay aiPlay;

		public DiceKingdoms.Interface.Interface @interface;

		[SerializeField]
		private PlayerColors playerColors;

		[Header("Settings")]
		[SerializeField]
		private LobbySettings lobbySettings;

		[HideInInspector]
		public Unity.Mathematics.Random random;

		public Func<ulong, byte[], Task<PlayerInventory>> loadPlayerInventory;

		private List<Player> players = new List<Player>();

		private List<ulong> internalPlayerIds = new List<ulong>();

		private NetworkedList<ulong> playerIds;

		private Dictionary<ulong, NetRef<Player>> playerRefs = new Dictionary<ulong, NetRef<Player>>();

		private Player.Snapshot[] playerSnapshots;

		private NetworkedVar<LobbySettings> lobbySettingsNetworked;

		public NetworkedList<Team> shuffledTeams = new NetworkedList<Team>();

		public bool startGame;

		private bool islandsSpawned;

		public Action onIslandSpawned = () => { };

		public Action onStartGame = () => { };

		public Action onEnterPhase = () => { };

		public Action onSyncPhase = () => { };

		public Action onEndGame = () => { };

		public Action<string> onExit = _ => { };

		public Action onReset = () => { };

		public Action onRejoin = () => { };

		public Action<Player, StructuredText> onDisasterLog = (_, _) => { };

		private ITurnPhase[] phaseOrder;

		public StartPhase startPhase;

		public HarvestPhase harvestPhase;

		public DisastersPhase disastersPhase;

		public BuildPhase buildPhase;

		public CombatPhase combatPhase;

		public WinPhase winPhase;

		public Log log;

		public Chat chat;

		private NetworkedVar<int> turnCounter = new NetworkedVar<int>();

		public IslandCollection islands;

		// Cached so OnEnable/OnDisable add and remove the same instance.
		private Func<bool> wantToQuitHandler;

		public List<Player> Players => players;

		public LobbySettings LobbySettings => lobbySettings;

		public bool GameStarting => islandsSpawned && !GameStarted;

		[field: NonSerialized]
		public bool GameStarted { get; private set; }

		public int TurnCounter
		{
			get
			{
				return turnCounter.Value;
			}
			private set
			{
				turnCounter.Value = value;
			}
		}

		public ITurnPhase TurnPhase { get; set; }

		event Action ILobbyGame.StartGame
		{
			add => onStartGame += value;
			remove => onStartGame -= value;
		}

		event Action<string> ILobbyGame.Exiting
		{
			add => onExit += value;
			remove => onExit -= value;
		}

		void ILobbyGame.Exit(string error)
		{
			Exit(error);
		}

		public Island Island(Player owner)
		{
			for (int i = 0, count = islands.Count; i < count; i++)
			{
				Island island = players[i].Island;
				if (island.Owner == owner)
				{
					return island;
				}
			}
			return null;
		}

		public void AddPlayer(Player player)
		{
			ulong id = player.InitialOwnerId;
			player.Ref = GetOrUpdateRef(id, player);
			Assert.IsFalse(players.Contains(player), "Player already in players.");
			players.Add(player);
			if (IsServer)
			{
				Assert.IsFalse(playerIds.Contains(id), "Player id already in playerIds.");
				playerIds.Add(id);
			}
		}

		public void RemovePlayer(Player player)
		{
			players.Remove(player);
			playerIds.Remove(player.InitialOwnerId);
			DestroyImmediate(player.gameObject);
		}

		public void TestAddPlayer(Player player)
		{
			ulong id = player.InitialOwnerId;
			player.Ref = GetOrUpdateRef(id, player);
			players.Add(player);
			internalPlayerIds.Add(id);
		}

		// One NetRef per initial owner id, reused on rejoin so references held elsewhere stay valid.
		private NetRef<Player> GetOrUpdateRef(ulong id, Player player)
		{
			if (playerRefs.TryGetValue(id, out NetRef<Player> netRef))
			{
				netRef.Value = player;
				return netRef;
			}
			netRef = new NetRef<Player> { Id = id, Value = player };
			playerRefs[id] = netRef;
			return netRef;
		}

		protected void Awake()
		{
			playerIds = new NetworkedList<ulong>(internalPlayerIds);
			phaseOrder = new ITurnPhase[] { harvestPhase, disastersPhase, buildPhase, combatPhase, winPhase };
			random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			islands = new IslandCollection(this);

			lobbySettings.InitDefault();
			lobbySettingsNetworked = new NetworkedVar<LobbySettings>(lobbySettings);
			lobbySettings.OnChange += OnLobbySettingsChanged;
			lobbySettingsNetworked.OnValueChanged += OnLobbySettingsReceived;
			if (IsOwner)
			{
				lobbySettingsNetworked.Value = lobbySettings;
			}

			Team[] teams = (Team[])playerColors.Teams.Clone();
			random.Shuffle(teams);
			shuffledTeams = new NetworkedList<Team>(new List<Team>(teams));

			// Built-in mods: match events (handlers added after the game's own field initializers, like ModCore's Awake postfix).
			DiceKingdoms.Mods.ModMatch.Attach(this);
		}

		private void OnLobbySettingsChanged()
		{
			if (!IsOwner)
			{
				return;
			}
			// Same instance, so Value would see no change: force the send.
			lobbySettingsNetworked.Value = lobbySettings;
			lobbySettingsNetworked.isDirty = true;
		}

		private void OnLobbySettingsReceived(LobbySettings _, LobbySettings newValue)
		{
			lobbySettings.CopyFrom(newValue);
		}

		protected void OnEnable()
		{
			if (wantToQuitHandler == null)
			{
				wantToQuitHandler = WantToQuit;
			}
			Application.wantsToQuit += wantToQuitHandler;
		}

		protected void OnDisable()
		{
			if (wantToQuitHandler != null)
			{
				Application.wantsToQuit -= wantToQuitHandler;
			}
		}

		protected void Start()
		{
			StartNetworking();
		}

		private void StartNetworking()
		{
			NetworkingManager networking = NetworkingManager.Singleton;
			if (networking == null)
			{
				Debug.Log("Skipping networking.");
				return;
			}
			networking.OnServerStarted += OnServerStarted;
			networking.ConnectionApprovalCallback += OnConnectionApproval;
			networking.OnClientDisconnectCallback += OnClientDisconnect;
		}

		// Host: the local player joins like any other client.
		private async void OnServerStarted()
		{
			if (GameStarted)
			{
				return;
			}
			NetworkingManager networking = NetworkingManager.Singleton;
			await OnJoin(networking.LocalClientId, networking.NetworkConfig.ConnectionData);
		}

		// Connection data is not checked (original behaviour).
		private async void OnConnectionApproval(byte[] data, ulong clientId, NetworkingManager.ConnectionApprovedDelegate callback)
		{
			Player player = null;
			Player[] existing = FindObjectsByType<Player>(FindObjectsSortMode.InstanceID);
			for (int i = 0; i < existing.Length; i++)
			{
				if (existing[i].InitialOwnerId == clientId)
				{
					player = existing[i]; // last match wins
				}
			}

			if (GameStarted || islandsSpawned)
			{
				// Match running: only players of this match may come back. Built-in mods (ModCore match guard): the Steam owner
				// also refuses one who lacks a rule this match uses or a mod civilization somebody plays.
				if (player == null || !DiceKingdoms.Mods.MatchGuard.MayRejoin(clientId))
				{
					Approve(false, clientId, callback);
				}
				else
				{
					Approve(true, clientId, callback);
					OnRejoin(player);
				}
				return;
			}

			if (players.Count > MAX_PLAYERS - 1)
			{
				Approve(false, clientId, callback);
				return;
			}

			Approve(true, clientId, callback);
			if (player == null)
			{
				await OnJoin(clientId, data);
			}
		}

		private static void Approve(bool approve, ulong clientId, NetworkingManager.ConnectionApprovedDelegate callback)
		{
			Debug.Log(string.Format("Approve={0} {1}.", approve, clientId));
			callback(false, null, approve, null, null);
		}

		private async Task OnJoin(ulong clientId, byte[] data)
		{
			Player player = Instantiate(playerPrefab, playersHolder);
			player.Inventory = await loadPlayerInventory(clientId, data);
			player.NetworkedObject.SpawnWithOwnership(clientId);
		}

		private void OnRejoin(Player player)
		{
			player.NetworkedObject.ChangeOwnership(player.InitialOwnerId);
			Island[] allIslands = FindObjectsByType<Island>(FindObjectsSortMode.InstanceID);
			for (int i = 0; i < allIslands.Length; i++)
			{
				Island island = allIslands[i];
				if (island.Owner == player)
				{
					island.NetworkedObject.ChangeOwnership(player.InitialOwnerId);
				}
			}
			log.AddMessage(FormattableStringFactory.Create("{0} reconnected.", player));
			InvokeClientRpcOnClient(StartGameRPC, player.InitialOwnerId);
			TurnPhase.Rejoin(player);
		}

		private void OnQuit(Player player)
		{
			log.AddMessage(FormattableStringFactory.Create("{0} disconnected.", player));
		}

		private void OnClientDisconnect(ulong clientId)
		{
			if (!IsServer)
			{
				return;
			}
			for (int i = 0; i < players.Count; i++)
			{
				Player player = players[i];
				if (player.InitialOwnerId != clientId)
				{
					continue;
				}
				if (GameStarted)
				{
					OnQuit(player);
				}
				else
				{
					RemovePlayer(player);
				}
				return;
			}
		}

		private bool WantToQuit()
		{
			NetworkingManager networking = NetworkingManager.Singleton;
			if (networking == null || (!networking.IsClient && !networking.IsServer))
			{
				return true;
			}
			StartCoroutine(QuitRoutine());
			return false;
		}

		// Leaves the session cleanly, then quits for real.
		private IEnumerator QuitRoutine()
		{
			Debug.Log("Want to quit.");
			UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
			NetworkingManager networking = NetworkingManager.Singleton;
			if (networking != null)
			{
				// Rebuild: an exception while leaving (e.g. a phase in an unexpected state) must not keep the game
				// open; the original's coroutine stopped there and only a second quit request closed the game.
				try
				{
					if (networking.IsHost)
					{
						networking.StopHost();
					}
					else if (networking.IsClient)
					{
						networking.StopClient();
					}
					else if (networking.IsServer)
					{
						networking.StopServer();
					}
					FullReset();
				}
				catch (Exception exception)
				{
					Debug.LogException(exception);
				}
				yield return new WaitForSecondsRealtime(QuitDelay);
			}
			Application.Quit();
		}

		protected void Update()
		{
			if (IsServer)
			{
				if (!GameStarted)
				{
					UpdateInit();
				}
				else
				{
					UpdateTurnPhase();
				}
			}
			else
			{
				UpdateClientPlayers();
			}

			if (GameStarted && players.Count > 0)
			{
				UpdatePlayerSnapshots();
			}
		}

		public void AddAI(Player.AIState? aiState = null, int? slotOpt = null)
		{
			if (GameStarted || islandsSpawned || players.Count > MAX_PLAYERS - 1)
			{
				return;
			}
			Player player = Instantiate(playerPrefab, playersHolder);
			// AIs get the host's unlocks (fallback set in the demo; the original also in Training, removed in the rebuild).
			player.Inventory = SteamworksInit.IsSteamAndDemo ? PlayerInventory.FALLBACK : players[0].Inventory;
			// The strategy is drawn only for AIs without a preset state.
			player.AI = aiState ?? new Player.AIState(Player.AIState.DifficultyLevel.PEASANT, random.NextSample(AIStrategies));
			if (slotOpt.HasValue)
			{
				player.JoinStartGameSlot(slotOpt.Value);
			}
			player.NetworkedObject.SpawnWithOwnership(OwnerClientId);
		}

		// The phase sets TurnPhase itself in Enter.
		private void ChangeTurnPhase(ITurnPhase turnPhase)
		{
			TurnPhase?.Exit();
			turnPhase.Enter(false);
			NotifyTurn();
		}

		private void RestoreTurnPhase(ITurnPhase turnPhase)
		{
			Assert.IsNull(TurnPhase);
			turnPhase.Enter(true);
			NotifyTurn();
		}

		private static void NotifyTurn()
		{
			if (!Player.LocalPlayer.IsDefeated)
			{
				global::Utility.TaskbarNotify.TaskbarNotify.NotifyIfUnfocused();
			}
		}

		[ClientRPC]
		private void StartGameRPC()
		{
			if (!IsServer)
			{
				StartGame();
			}
		}

		private void StartGame()
		{
			islandsSpawned = true;
			GameStarted = true;
			snapshotStore.Init(islands.Count);
			if (IsServer)
			{
				TurnCounter = 1;
				InvokeClientRpcOnEveryone(StartGameRPC);
				for (int i = 0, count = islands.Count; i < count; i++)
				{
					islands[i].Sync();
				}
			}
			else
			{
				UpdateClientPlayers();
			}

			int humans = 0;
			for (int i = 0; i < players.Count; i++)
			{
				if (!players[i].IsAI)
				{
					humans++;
				}
			}
			// Single human: no turn timer.
			if (humans < 2)
			{
				lobbySettings.timerSpeed.Value = LobbySettings.TimerSpeed.UNLIMITED;
			}

			onStartGame();
			if (IsServer)
			{
				ChangeTurnPhase(startPhase);
			}
		}

		public void EndGame()
		{
			onEndGame();
		}

		public void Exit([CanBeNull] string errorOpt = null)
		{
			onExit(errorOpt);
		}

		// Server, lobby: spawn the islands once requested, then start when every player has them.
		private void UpdateInit()
		{
			if (!islandsSpawned)
			{
				if (startGame)
				{
					startGame = false;
					SpawnIslands();
					islandsSpawned = true;
				}
				return;
			}

			bool ready = true;
			int playerCount = players.Count;
			for (int i = 0; i < playerCount; i++)
			{
				Player player = players[i];
				if (player.loadedIslands.Count != playerCount)
				{
					ready &= player.IsAI;
				}
				ready &= player.Island.grid.IsMeshGenerated;
			}
			if (!ready)
			{
				return;
			}
			onIslandSpawned();
			StartGame();
		}

		private void UpdateTurnPhase()
		{
			ITurnPhase turnPhase = TurnPhase;
			switch (turnPhase.State)
			{
				case PhaseState.ACTIVE:
					if (turnPhase.IsReady())
					{
						turnPhase.Sync();
					}
					break;
				case PhaseState.SYNC:
					if (turnPhase.IsSynced())
					{
						// Next phase that does not skip itself; wrapping starts a new turn.
						int index = Array.IndexOf(phaseOrder, turnPhase);
						do
						{
							if (++index == phaseOrder.Length)
							{
								TurnCounter++;
								index = 0;
							}
						}
						while (phaseOrder[index].ShouldSkip());
						ChangeTurnPhase(phaseOrder[index]);
					}
					break;
				case PhaseState.INACTIVE:
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		// Client: rebuild the player list whenever it no longer matches the host's playerIds.
		private void UpdateClientPlayers()
		{
			int count = playerIds.Count;
			if (count == players.Count)
			{
				bool same = true;
				for (int i = 0; same && i < count; i++)
				{
					same = players[i].InitialOwnerId == playerIds[i];
				}
				if (same)
				{
					return;
				}
			}

			players.Clear();
			Player[] existing = FindObjectsByType<Player>(FindObjectsSortMode.InstanceID);
			for (int i = 0; i < count; i++)
			{
				ulong id = playerIds[i];
				for (int j = 0; j < existing.Length; j++)
				{
					if (existing[j].InitialOwnerId == id)
					{
						AddPlayer(existing[j]);
						break;
					}
				}
			}
		}

		// Kept current every frame so a new host can rebuild the match (Restore).
		private void UpdatePlayerSnapshots()
		{
			int count = players.Count;
			if (playerSnapshots == null || playerSnapshots.Length != count)
			{
				playerSnapshots = new Player.Snapshot[count];
			}
			for (int i = 0; i < playerSnapshots.Length; i++)
			{
				playerSnapshots[i] = players[i].ExportSnapshot();
			}
		}

		public void FullReset()
		{
			Debug.Log("Game State Reset.");
			TempEffects.Instance?.Clear(); // TempEffects is not rewritten yet
			Player.LocalPlayer = null;
			players.Clear();
			internalPlayerIds.Clear(); // raw list: no network change is sent
			TurnCounter = 0;
			if (TurnPhase != null)
			{
				if (TurnPhase.State == PhaseState.ACTIVE)
				{
					TurnPhase.Sync();
				}
				TurnPhase.Exit();
				TurnPhase = null;
			}
			// GameStarted stays as is (original behaviour).
			startGame = false;
			islandsSpawned = false;
			onReset();
			// Built-in mods: the match is over; lobby rules follow the lobby again (ModCore's FullReset postfix).
			DiceKingdoms.Mods.ModMatch.FullReset();
		}

		// Host migration: rebuild players and islands from the last complete snapshot.
		public bool Restore()
		{
			SnapshotStore.Snapshot? latest = snapshotStore.GetLatestSnapshot();
			if (!latest.HasValue)
			{
				return false;
			}
			SnapshotStore.Snapshot snapshot = latest.Value;
			Debug.Log(string.Format("Restoring Turn={0}, Phase={1}.", snapshot.Turn, snapshot.Phase));

			islandsSpawned = true;
			IReadOnlyList<(IslandGrid.SyncData, Statistics.SyncData)> data = snapshot.Data;
			for (int i = 0; i < playerSnapshots.Length; i++)
			{
				Player.Snapshot playerSnapshot = playerSnapshots[i];
				Player player = Instantiate(playerPrefab, playersHolder);
				player.ImportSnapshot(playerSnapshot);
				player.NetworkedObject.Spawn();
				AddPlayer(player);

				Island island = Instantiate(islandPrefab, playerSnapshot.IslandPosition, Quaternion.identity, islandsHolder);
				island.Owner = player;
				player.Island = island;
				(IslandGrid.SyncData grid, Statistics.SyncData statistics) = data[i];
				island.grid.ApplySync(grid);
				island.statistics.ApplySync(statistics);
				island.Recompute();
			}

			for (int i = 0, count = islands.Count; i < count; i++)
			{
				Island island = islands[i];
				island.NetworkedObject.SpawnWithOwnership(island.Owner.OwnerClientId);
			}

			random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			TurnCounter = snapshot.Turn;
			onStartGame();
			onRejoin();
			RestoreTurnPhase(snapshot.Phase < 0 ? startPhase : phaseOrder[snapshot.Phase]);
			return true;
		}

		// Server, game start: world layout and fair island shapes, all from the match random.
		private void SpawnIslands()
		{
			// Built-in mods: the host fixes the lobby rules before any island is made (ModCore's SpawnIslands prefix).
			DiceKingdoms.Mods.ModMatch.IslandsSpawning();
			// Built-in mods (LobbyRules): the match's grid size and generation parameters (the game's own ones with the rules at default); the mod
			// wrote them into the prefab, which the spacing below and the generation read.
			IslandGrid prefabGrid = islandPrefab.grid;
			DiceKingdoms.Mods.IslandRules.ForSpawn(prefabGrid, out int2 gridSize, out IslandGeneration.Parameters generationParameters);
			float halfY = gridSize.y * 0.5f;
			float halfX = gridSize.x * 0.5f;
			float halfDiagonal = math.sqrt(halfY * halfY + halfX * halfX);
			float step = halfDiagonal * IslandSpacingStep;
			int playerCount = players.Count;

			// 1. Positions: tightest packing in a growing 16:9 ellipse turned 45 degrees, no grid overlap.
			var points = new List<float2>(playerCount);
			for (int i = 0; i < playerCount; i++)
			{
				float radius = step;
				float2 point;
				while (true)
				{
					var ellipse = new Ellipse(float2.zero, new float2(Sqrt2, -Sqrt2), new float2(Sqrt2, Sqrt2), new float2(radius * LayoutAspect, radius));
					point = ellipse.Sample(ref random);
					bool overlaps = false;
					for (int j = 0; j < points.Count; j++)
					{
						float2 other = points[j];
						if (math.abs(point.x - other.x) <= gridSize.x && math.abs(point.y - other.y) <= gridSize.y)
						{
							overlaps = true;
						}
					}
					// Squared length against the unsquared half diagonal, as in the original.
					if (halfDiagonal < point.y * point.y + point.x * point.x && !overlaps)
					{
						break;
					}
					radius += step;
				}
				points.Add(point);
			}
			points.Sort(CompareAngle);

			// 2. Shapes: generate 256, keep the median ones, shuffle.
			var outputs = new NativeArray<IslandGeneration.GenerateOutput>(playerCount, Allocator.Temp, NativeArrayOptions.ClearMemory);
			var generated = new NativeArray<IslandGeneration.GenerateOutput>(GeneratedIslandCount, Allocator.TempJob, NativeArrayOptions.ClearMemory);
			for (int i = 0; i < generated.Length; i++)
			{
				generated[i] = prefabGrid.GenerateJob(random.NextUInt(1u, uint.MaxValue), generationParameters, gridSize);
			}
			for (int i = 0; i < generated.Length; i++)
			{
				generated[i].Complete();
			}
			generated.Sort();
			int keepStart = (generated.Length - outputs.Length) / 2;
			for (int i = 0; i < generated.Length; i++)
			{
				int kept = i - keepStart;
				if (kept < 0 || kept >= outputs.Length)
				{
					generated[i].Dispose();
				}
				else
				{
					outputs[kept] = generated[i];
				}
			}
			random.Shuffle(outputs);
			generated.Dispose();

			// 3. Spawn one island per player, in list order.
			for (int i = 0; i < playerCount; i++)
			{
				Player player = players[i];
				float2 point = points[i];
				float2 corner = new float2(math.round(point.x - gridSize.x * 0.5f), math.round(point.y - gridSize.y * 0.5f));
				Island island = Instantiate(islandPrefab, (Vector3)corner.X0Y(), Quaternion.identity, islandsHolder);
				island.Owner = player;
				player.Island = island;
				island.NetworkedObject.SpawnWithOwnership(player.OwnerClientId);
				island.grid.SetGenerateOutput(outputs[i]);
			}
			for (int i = 0; i < outputs.Length; i++)
			{
				outputs[i].Dispose();
			}
			outputs.Dispose();
			DiceKingdoms.Mods.IslandRules.SpawnDone();
		}

		private static float Angle(float2 center)
		{
			return (float)Math.Atan2(center.y, center.x);
		}

		// Key of the snapshot being built now: during SYNC it already names the next phase.
		public SnapshotStore.Key SnapshotKey(Player player)
		{
			int turn = turnCounter.Value;
			ITurnPhase turnPhase = TurnPhase;
			int phase = Array.IndexOf(phaseOrder, turnPhase);
			if (turnPhase != null && turnPhase.State == PhaseState.SYNC && !(turnPhase is WinPhase))
			{
				do
				{
					if (++phase == phaseOrder.Length)
					{
						turn++;
						phase = 0;
					}
				}
				while (phaseOrder[phase].ShouldSkip());
			}
			return new SnapshotStore.Key(players.IndexOf(player), turn, phase);
		}

		public SnapshotStore.Key SnapshotKey(Player player, int turn, ITurnPhase turnPhase)
		{
			return new SnapshotStore.Key(players.IndexOf(player), turn, Array.IndexOf(phaseOrder, turnPhase));
		}
	}
}
