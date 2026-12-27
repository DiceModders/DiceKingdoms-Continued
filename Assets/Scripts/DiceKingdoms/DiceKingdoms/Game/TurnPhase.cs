using System;
using System.Collections.Generic;
using DiceKingdoms.Environment;
using DiceKingdoms.Interface;
using MLAPI;
using MLAPI.Messaging;
using UnityEngine;
using UnityEngine.Assertions;

namespace DiceKingdoms.Game
{
	// One turn phase (state machine ACTIVE -> SYNC -> INACTIVE). The host decides the timing (GameState.UpdateTurnPhase)
	// and mirrors Enter/Sync/Exit to the clients by RPC; ApplyChanges runs on the host only, clients get the results
	// through the island sync that follows it. WIRE: RPC names and parameter types are frozen.
	[RequireComponent(typeof(GameState))]
	public abstract class TurnPhase<TData, TIslandState> : NetworkedBehaviour, ITurnPhase where TData : PhaseData<TData, TIslandState> where TIslandState : IPhaseIslandState<TIslandState>, new()
	{
		public new string name;

		public float timeLimit;

		public float timeLimitSync;

		public float timeOfDay;

		private readonly Dictionary<Island, TData> islandData = new Dictionary<Island, TData>();

		private readonly Dictionary<ulong, TIslandState> islandStates = new Dictionary<ulong, TIslandState>();

		private float enterTime;

		private PhaseInterface<TData, TIslandState> @interface;

		private float syncTime;

		private bool changesApplied;

		private List<(Island, IslandGrid.SyncData, Statistics.SyncData)> snapshot = new List<(Island, IslandGrid.SyncData, Statistics.SyncData)>();

		// Rebuild: islands and their data in insertion order (same order as the dictionary), looped without enumerators.
		private readonly List<Island> islandList = new List<Island>();

		private readonly List<TData> dataList = new List<TData>();

		private Action onChangesApplied;

		private static DayNightCycle dayNightCycle;

		public IPhaseInterface Interface => @interface;

		public GameState GameState { get; private set; }

		private static float Time => ITurnPhase.Time;

		// Banner time of the phase interface (0 without interface or banner).
		public float BannerDuration => (object)@interface != null ? @interface.BannerDuration.GetValueOrDefault() : 0f;

		private float TimeLimitSync => timeLimitSync;

		public float TimeSinceSync => Time - syncTime;

		public float TimeRemainingSync => TimeLimitSync - TimeSinceSync;

		public PhaseState State { get; private set; } = PhaseState.INACTIVE;

		public string Name => name;

		// FAST = timeLimit, SLOW = x1.5, UNLIMITED = +infinity.
		public float TimeLimit
		{
			get
			{
				switch (GameState.LobbySettings.timerSpeed.Value)
				{
					case LobbySettings.TimerSpeed.FAST:
						return timeLimit;
					case LobbySettings.TimerSpeed.SLOW:
						return timeLimit * 1.5f;
					case LobbySettings.TimerSpeed.UNLIMITED:
						return float.PositiveInfinity;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}
		}

		public float TimeSinceEnter => Time - enterTime;

		public float TimeRemaining => TimeLimit - TimeSinceEnter;

		protected void Awake()
		{
			GameState = GetComponent<GameState>();
			GameState.onStartGame += OnStartGame;
		}

		// Binds the phase interface and every island's phase data when the match starts.
		private void OnStartGame()
		{
			if (IsClient)
			{
				// Rebuild: also finds an interface under a not yet activated HUD object.
				@interface = FindFirstObjectByType<PhaseInterface<TData, TIslandState>>(FindObjectsInactive.Include);
				Assert.IsNotNull(@interface, "Phase `" + name + "` interface found.");
			}
			islandData.Clear();
			islandList.Clear();
			dataList.Clear();
			foreach (Island island in GameState.islands)
			{
				TData data = island.GetComponent<TData>();
				islandData.Add(island, data);
				islandList.Add(island);
				dataList.Add(data);
				Assert.IsNotNull(data, "Phase `" + name + "` data found.");
				data.turnPhase = this;
				if (island.Owner == Player.LocalPlayer && @interface != null)
				{
					@interface.Data = data;
				}
				ulong ownerId = island.Owner.InitialOwnerId;
				if (!islandStates.ContainsKey(ownerId))
				{
					islandStates.Add(ownerId, new TIslandState());
				}
			}
		}

		public TData Data(Island island)
		{
			return islandData[island];
		}

		public IPhaseData PhaseData(Island island)
		{
			return Data(island);
		}

		public TIslandState IslandState(Island island)
		{
			return islandStates[island.Owner.InitialOwnerId];
		}

		public virtual void Enter(bool restore = false)
		{
			Enter(restore, null);
		}

		private void Enter(bool restore, float? enterTimeOpt)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Phase.Auto();
#endif
			Assert.AreEqual(PhaseState.INACTIVE, State, "is INACTIVE");
			GameState.TurnPhase = this;
			enterTime = enterTimeOpt ?? Time;
			if (IsServer)
			{
				TakeSnapshot();
			}
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(EnterRPC, enterTime);
			}
			State = PhaseState.ACTIVE;
			if (!restore)
			{
				Reset();
			}
			GameState.onEnterPhase();
			for (int i = 0; i < dataList.Count; i++)
			{
				dataList[i].enabled = true;
			}
			if (IsClient)
			{
				@interface.enabled = true;
			}
			for (int i = 0; i < dataList.Count; i++)
			{
				dataList[i].Enter(restore);
			}
			if (IsClient)
			{
				@interface.Enter();
				if (dayNightCycle == null)
				{
					dayNightCycle = FindFirstObjectByType<DayNightCycle>();
				}
				dayNightCycle.TimeOfDay = timeOfDay;
			}
		}

		public abstract void Reset();

		public void Sync()
		{
			Sync(null);
		}

		private void Sync(float? syncTimeOpt)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Phase.Auto();
#endif
			Assert.AreEqual(PhaseState.ACTIVE, State, "is ACTIVE");
			syncTime = syncTimeOpt ?? Time;
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(SyncRPC, syncTime);
			}
			if (IsServer)
			{
				// AI players make their moves when the phase ends.
				for (int i = 0; i < dataList.Count; i++)
				{
					TData data = dataList[i];
					Player.AIState? ai = data.Owner.AI;
					if (ai.HasValue)
					{
						data.Owner.AI = GameState.aiPlay.PlayPhase(data, ai.Value);
					}
				}
			}
			State = PhaseState.SYNC;
			GameState.onSyncPhase();
			if (IsServer)
			{
				changesApplied = false;
				ApplyChanges(onChangesApplied ??= OnChangesApplied);
			}
			if (IsClient)
			{
				@interface.Sync();
			}
		}

		// As in the original: after the host applied the phase, recompute, snapshot and push every island.
		private void OnChangesApplied()
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Results.Auto();
#endif
			changesApplied = true;
			for (int i = 0; i < islandList.Count; i++)
			{
				Recompute(islandList[i]);
			}
			TakeSnapshot();
			for (int i = 0; i < islandList.Count; i++)
			{
				SyncIsland(islandList[i]);
			}
		}

		public virtual void Exit()
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Phase.Auto();
#endif
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(ExitRPC);
			}
			Assert.AreEqual(PhaseState.SYNC, State, "is SYNC");
			State = PhaseState.INACTIVE;
			for (int i = 0; i < dataList.Count; i++)
			{
				TData data = dataList[i];
				data.Exit();
				data.enabled = false;
			}
			if (@interface != null)
			{
				@interface.enabled = false;
			}
		}

		// Host: brings a reconnected player back into the running phase (snapshots, enter/sync time, per-island state).
		public virtual void Rejoin(Player player)
		{
			if (State == PhaseState.INACTIVE)
			{
				return;
			}
			for (int i = 0; i < snapshot.Count; i++)
			{
				(Island island, IslandGrid.SyncData grid, Statistics.SyncData statistics) = snapshot[i];
				var key = island.GameState.SnapshotKey(island.Owner);
				island.grid.RestoreSnapshot(key, grid, player);
				island.statistics.RestoreSnapshot(key, statistics, player);
			}
			InvokeClientRpcOnClient(RejoinRPC, player.InitialOwnerId);
			InvokeClientRpcOnClient(EnterRPC, player.InitialOwnerId, enterTime);
			if (State == PhaseState.SYNC)
			{
				InvokeClientRpcOnClient(SyncRPC, player.InitialOwnerId, syncTime);
			}
			foreach (Island island in GameState.islands)
			{
				PhaseData(island).Rejoin(player);
			}
		}

		// Host: every island ready (or the timer ran out), never during the phase banner. Also drives Player.IsAwaited.
		public bool IsReady()
		{
			bool ready = true;
			for (int i = 0; i < islandList.Count; i++)
			{
				Island island = islandList[i];
				bool islandReady = IsReady(island);
				island.Owner.IsAwaited = !islandReady;
				ready &= islandReady;
			}
			if (BannerDuration <= TimeSinceEnter)
			{
				return ready || TimeRemaining < 0f;
			}
			return false;
		}

		// Host: changes applied, every island's grid and statistics acknowledged, and the sync time over.
		public bool IsSynced()
		{
			List<Player> players = GameState.Players;
			for (int i = 0; i < players.Count; i++)
			{
				Player player = players[i];
				player.IsAwaited = Acknowledgeable.IsAwaited(player.InitialOwnerId);
			}
			bool synced = true;
			for (int i = 0; i < islandList.Count; i++)
			{
				Island island = islandList[i];
				synced &= island.grid.IsAcknowledged() && island.statistics.IsAcknowledged();
			}
			if (!(changesApplied & synced))
			{
				return false;
			}
			return TimeRemainingSync < 0f;
		}

		public virtual bool ShouldSkip()
		{
			return false;
		}

		public bool IsReady(Island island)
		{
			TData data = Data(island);
			if (data.HasSkipped || data.NothingToDo)
			{
				return true;
			}
			Player owner = island.Owner;
			return !owner.IsConnected || owner.IsDefeated;
		}

		private void TakeSnapshot()
		{
			snapshot.Clear();
			for (int i = 0; i < islandList.Count; i++)
			{
				Island island = islandList[i];
				snapshot.Add((island, island.grid.BuildSnapshot(), island.statistics.BuildSnapshot()));
			}
		}

		[ClientRPC]
		private void EnterRPC(float enterTime)
		{
			if (!IsServer)
			{
				Enter(false, enterTime);
			}
		}

		[ClientRPC]
		private void SyncRPC(float syncTime)
		{
			if (!IsServer)
			{
				Sync(syncTime);
			}
		}

		[ClientRPC]
		private void RejoinRPC()
		{
			GameState.onRejoin();
		}

		private static void Recompute(Island island)
		{
			island.Recompute();
			RecomputeIsDefeated(island);
		}

		// Defeated = no Castle left on the island.
		private static void RecomputeIsDefeated(Island island)
		{
			Player owner = island.Owner;
			bool hasCastle = false;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type is BuildingTypeCastle)
				{
					hasCastle = true;
					break;
				}
			}
			owner.IsDefeated = !hasCastle;
		}

		// Host, while in SYNC: defeat follows the island live (combat, disasters).
		protected void Update()
		{
			if (!IsServer || State != PhaseState.SYNC)
			{
				return;
			}
			for (int i = 0; i < islandList.Count; i++)
			{
				RecomputeIsDefeated(islandList[i]);
			}
		}

		private static void SyncIsland(Island island)
		{
			island.Sync();
		}

		[ClientRPC]
		private void ExitRPC()
		{
			if (!IsServer)
			{
				Exit();
			}
		}

		protected abstract void ApplyChanges(Action done);
	}
}
