using MLAPI;
using MLAPI.Messaging;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// One island's part of a turn phase (component on the island). The per-island state (TState) lives in the
	// TurnPhase, keyed by the owner's initial id, so it survives a reconnect. WIRE: RPC names and parameters frozen.
	[RequireComponent(typeof(Island))]
	public abstract class PhaseData<TData, TState> : NetworkedBehaviour, IPhaseData where TData : PhaseData<TData, TState> where TState : IPhaseIslandState<TState>, new()
	{
		public TurnPhase<TData, TState> turnPhase;

		private TState stateCache;

		// Local flag: the owner pressed Ready (or auto-skipped). The host learns it through SkipRPC.
		public bool HasSkipped { get; private set; }

		public Island Island { get; private set; }

		public GameState GameState => Island.GameState;

		public Player Owner => Island.Owner;

		// Actions on this island are applied to the local grid at once (own island, AI islands on the host,
		// team mates, or every island while the local player is defeated).
		public bool Preview { get; private set; }

		public TState State
		{
			get
			{
				if (stateCache == null)
				{
					stateCache = turnPhase.IslandState(Island);
				}
				return stateCache;
			}
		}

		public abstract bool NothingToDo { get; }

		protected void Awake()
		{
			Island = GetComponent<Island>();
		}

		[ServerRPC(RequireOwnership = true)]
		private void SkipRPC()
		{
			if (!IsOwner)
			{
				Skip();
			}
		}

		public void Skip()
		{
			if (IsOwner)
			{
				InvokeServerRpc(SkipRPC);
			}
			HasSkipped = true;
		}

		public void Enter(bool restore)
		{
			HasSkipped = false;
			Player owner = Owner;
			bool preview;
			if (owner.IsInitialOwner)
			{
				preview = true;
			}
			else if (IsServer && owner.IsAI)
			{
				preview = true;
			}
			else if (GameState.LobbySettings.Teams)
			{
				preview = Team.Same(owner, Player.LocalPlayer);
			}
			else
			{
				preview = Player.LocalPlayer.IsDefeated;
			}
			Preview = preview;
			if (!restore)
			{
				Reset();
			}
			else if (IsClient)
			{
				OnRejoinClient();
			}
		}

		protected abstract void Reset();

		public virtual void Exit()
		{
		}

		// Host: sends this island's phase state to a reconnected client.
		public virtual void Rejoin(Player player)
		{
			InvokeClientRpcOnClient(RejoinClientRPC, player.InitialOwnerId, State);
		}

		[ClientRPC]
		private void RejoinClientRPC(TState state)
		{
			State.CopyFrom(state);
			OnRejoinClient();
		}

		protected abstract void OnRejoinClient();
	}
}
