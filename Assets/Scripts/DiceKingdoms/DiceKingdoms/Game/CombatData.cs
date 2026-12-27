using System;
using System.Collections;
using System.Collections.Generic;
using DiceKingdoms.Network;
using MLAPI.Messaging;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;

namespace DiceKingdoms.Game
{
	// One island's part of the combat phase. ACTIVE: its owner plans attacks (one per free dock, soldiers not yet
	// planned, unlocked families, target not on the same team). SYNC: the host builds every island's deployments
	// (CombatPhase.CreateDeployments) and sends them (DoPrepareCombatRPC); every client then simulates the fight on
	// this island itself (CombatGrid, deterministic) and acknowledges its end. WIRE: RPC names/parameters frozen.
	public class CombatData : PhaseData<CombatData, CombatIslandState>
	{
		public readonly struct AttackPlan
		{
			private readonly NetRef<Player> playerRef;

			public readonly int2 shipPosition;

			public readonly Building.Id target;

			public readonly (Unit.Family unitFamily, int count)[] unitCounts;

			public readonly Building.Id sourceDock;

			// Target island (stored through its owner's network reference).
			public Island island => playerRef.Value.Island;

			public int UnitCount
			{
				get
				{
					int sum = 0;
					for (int i = 0; i < unitCounts.Length; i++)
					{
						sum += unitCounts[i].count;
					}
					return sum;
				}
			}

			public AttackPlan(Island island, int2 shipPosition, Building.Id target, (Unit.Family unitFamily, int count)[] unitCounts, Building.Id sourceDock)
			{
				playerRef = island.Owner.Ref;
				this.shipPosition = shipPosition;
				this.target = target;
				this.unitCounts = unitCounts;
				this.sourceDock = sourceDock;
			}
		}

		[SerializeField]
		private CombatGrid combatGridPrefab;

		[SerializeField]
		private Acknowledgeable acknowledgeCombatEnd;

		public const float DEBARK_DELAY = 5f;

		// Combat start delay of this DoPrepareCombat.
		private float prepareDelay;

		private Action onAcknowledged;

		private Action prepareDone;

		private Func<float> combatTime;

		private Action combatDone;

		public List<Building.Id> AvailableDocks => State.AvailableDocks;

		public int DeployedUnits
		{
			get => State.DeployedUnits;
			private set => State.DeployedUnits = value;
		}

		// Soldiers are the stored military resource; those already planned this turn are not available.
		public int UnDeployedUnits => Island.statistics.Storage.stored.military - State.DeployedUnits;

		public List<AttackPlan> PlannedAttacks => State.PlannedAttacks;

		public List<Deployment> Deployments => State.Deployments;

		// As in the original: nothing to plan without soldiers or without a free dock; else ready once deployments exist.
		public override bool NothingToDo
		{
			get
			{
				if (UnDeployedUnits == 0)
				{
					return true;
				}
				if (State.AvailableDocks.Count == 0)
				{
					return true;
				}
				return State.Deployments.Count > 0;
			}
		}

		public CombatGrid CombatGrid { get; private set; }

		public event Action<CombatData, AttackPlan> OnPlanAttack;

		public event Action<CombatData, float> OnPrepareCombat;

		public event Action<CombatGrid> OnCombatStart;

		[ClientRPC]
		private void DoPrepareCombatRPC(Deployment[] deployments)
		{
			if (!IsServer)
			{
				DoPrepareCombat(deployments);
			}
		}

		// Runs on every machine; the host also sends the list. Start delay = clamp(5 s - time since the phase
		// sync, 0, 5 s); the grid's clock is TimeSinceSync - 5 s on every machine. A grid only when someone attacks
		// this island (a deployment's owner is not the island owner); otherwise the end is acknowledged at once.
		private void DoPrepareCombat(Deployment[] deployments)
		{
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(DoPrepareCombatRPC, deployments);
			}
			List<Deployment> list = State.Deployments;
			list.Clear();
			list.AddRange(deployments);
			float delay = math.clamp(DEBARK_DELAY - turnPhase.TimeSinceSync, 0f, DEBARK_DELAY);
			prepareDelay = delay;
			OnPrepareCombat?.Invoke(this, delay);
			Player owner = Island.Owner;
			bool attacked = false;
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i].Owner != owner)
				{
					attacked = true;
					break;
				}
			}
			if (attacked)
			{
				StartCoroutine(StartCombatLater());
			}
			else
			{
				AcknowledgeEnd();
			}
		}

		private IEnumerator StartCombatLater()
		{
			yield return new WaitForSeconds(prepareDelay);
			CombatGrid = Instantiate(combatGridPrefab, transform);
			CombatGrid.Init(Island.grid, State.Deployments.ToArray(), combatTime ??= CombatTime, combatDone ??= AcknowledgeEnd);
			OnCombatStart?.Invoke(CombatGrid);
		}

		private float CombatTime()
		{
			return turnPhase.TimeSinceSync - DEBARK_DELAY;
		}

		private void AcknowledgeEnd()
		{
			if (Player.LocalPlayer != null)
			{
				Player.LocalPlayer.Acknowledge(acknowledgeCombatEnd);
			}
		}

		// As in the original (host): waits for every client's end of this island's fight, then done.
		public void PrepareCombat(Deployment[] deployments, Action done)
		{
			Assert.IsTrue(IsServer, "IsServer");
			acknowledgeCombatEnd.Reset();
			prepareDone = done;
			onAcknowledged ??= OnAcknowledged;
			// Rebuild: the handler is one cached delegate, so a wait that never ended must not leave a second copy.
			acknowledgeCombatEnd.onAcknowledged -= onAcknowledged;
			acknowledgeCombatEnd.onAcknowledged += onAcknowledged;
			DoPrepareCombat(deployments);
		}

		private void OnAcknowledged()
		{
			prepareDone?.Invoke();
			acknowledgeCombatEnd.onAcknowledged -= onAcknowledged;
		}

		// As in the original: after the base state, a reconnecting client in SYNC gets the deployments and is awaited too.
		public override void Rejoin(Player player)
		{
			base.Rejoin(player);
			if (turnPhase.State != PhaseState.SYNC)
			{
				return;
			}
			acknowledgeCombatEnd.Rejoin(player.InitialOwnerId);
			InvokeClientRpcOnClient(DoPrepareCombatRPC, player.InitialOwnerId, State.Deployments.ToArray());
		}

		// As in the original: the interface shows the planned attacks again.
		protected override void OnRejoinClient()
		{
			List<AttackPlan> plans = State.PlannedAttacks;
			for (int i = 0; i < plans.Count; i++)
			{
				OnPlanAttack?.Invoke(this, plans[i]);
			}
		}

		public bool IsSoldierFamilyUnlocked(Unit.Family soldierFamily)
		{
			return Island.grid.IsSoldierFamilyUnlocked(soldierFamily);
		}

		public Unit.Type SoldierFamilyUnitType(Unit.Family soldierFamily)
		{
			return SoldierFamilyUnitType(Island, soldierFamily);
		}

		// As in the original: base soldier of the family; the last learnt ReplaceSoldiers of that family wins.
		public static Unit.Type SoldierFamilyUnitType(Island island, Unit.Family soldierFamily)
		{
			Unit.Type type = soldierFamily.BaseSoldier();
			IList<Technology> learnt = island.statistics.LearntTechnologies;
			for (int i = 0; i < learnt.Count; i++)
			{
				if (learnt[i] is ReplaceSoldiers replace && replace.unitFamily == soldierFamily)
				{
					type = replace.unitType;
				}
			}
			return type;
		}

		[ServerRPC]
		private void PlanAttackRPC(AttackPlan plan)
		{
			if (!IsOwner)
			{
				PlanAttack(plan);
			}
		}

		[ClientRPC]
		private void PlanAttackClientRPC(AttackPlan plan)
		{
			if (!IsServer)
			{
				PlanAttack(plan);
			}
		}

		// As in the original. Ship capacity and family caps are not checked here (only by the interface and the AI).
		public void PlanAttack(AttackPlan plan)
		{
			(Unit.Family unitFamily, int count)[] counts = plan.unitCounts;
			int total = 0;
			for (int i = 0; i < counts.Length; i++)
			{
				total += counts[i].count;
			}
			if (UnDeployedUnits < total)
			{
				return;
			}
			if (Team.Same(plan.island.Owner, Island.Owner))
			{
				return;
			}
			for (int i = 0; i < counts.Length; i++)
			{
				if (counts[i].count > 0 && !IsSoldierFamilyUnlocked(counts[i].unitFamily))
				{
					return;
				}
			}
			if (!State.AvailableDocks.Remove(plan.sourceDock))
			{
				return;
			}
			if (IsOwner)
			{
				InvokeServerRpc(PlanAttackRPC, plan);
			}
			if (IsServer)
			{
				InvokeClientRpcOnEveryoneExcept(PlanAttackClientRPC, OwnerClientId, plan);
			}
			State.PlannedAttacks.Add(plan);
			DeployedUnits += plan.UnitCount;
			OnPlanAttack?.Invoke(this, plan);
		}

		// As in the original: every dock of the island (building id order) is free again.
		protected override void Reset()
		{
			CombatIslandState state = State;
			state.PlannedAttacks.Clear();
			state.DeployedUnits = 0;
			state.AvailableDocks.Clear();
			foreach (Building building in Island.grid.Buildings)
			{
				if (building.type is BuildingTypeDock)
				{
					state.AvailableDocks.Add(building.id);
				}
			}
			state.Deployments.Clear();
		}

		public override void Exit()
		{
			base.Exit();
			if (CombatGrid != null)
			{
				CombatGrid.Reset();
				Destroy(CombatGrid.gameObject);
			}
		}
	}
}
