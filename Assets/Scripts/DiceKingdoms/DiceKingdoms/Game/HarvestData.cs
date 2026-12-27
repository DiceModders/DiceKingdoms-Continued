using System;
using System.Collections;
using System.Collections.Generic;
using MLAPI.Messaging;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Harvest phase on one island.
	// Host: dice rolls with the island's own random (IslandGrid.random), one NextSample per active housing
	// building in the order of the rolled ids: first roll = every building in id order, re-roll = the ids the owner sent.
	// Lock-step (every machine): re-roll count, yields bookkeeping, TotalYields (dice + producers + enemy rituals).
	// WIRE: ReRollRPC(Building.Id[]) (server, owner only), RollResultsRPC((Building.Id, ResourceAmount)[], int).
	public class HarvestData : PhaseData<HarvestData, HarvestIslandState>
	{
		public Action<(Building.Id building, ResourceAmount result)[]> onRollResults = _ => { };

		public Action<(Building.Id building, ResourceAmount result)[]> onRestore = _ => { };

		private const int BASE_RE_ROLLS = 2;

		// The first roll waits for the phase banner minus this (seconds).
		private const float FIRST_ROLL_EARLY = 0.1f;

		public int ReRollsRemaining
		{
			get => State.ReRollsRemaining;
			private set => State.ReRollsRemaining = value;
		}

		public int TotalReRolls
		{
			get => State.TotalReRolls;
			private set => State.TotalReRolls = value;
		}

		private Dictionary<Building.Id, ResourceAmount> Yields => State.Yields;

		public override bool NothingToDo => State.ReRollsRemaining < 1;

		public ResourceAmount TotalYields { get; private set; }

		// Host: a client owner's re-roll request (the host's own island is IsOwner).
		[ServerRPC(RequireOwnership = true)]
		private void ReRollRPC(Building.Id[] buildings)
		{
			if (!IsOwner)
			{
				ReRoll(buildings);
			}
		}

		// Owner: spends one re-roll and asks the host; host: rolls. No check that the ids are dice of this island.
		public void ReRoll(Building.Id[] buildingIds)
		{
			if (turnPhase.State != PhaseState.ACTIVE || buildingIds.Length == 0 || State.ReRollsRemaining <= 0)
			{
				return;
			}
			ReRollsRemaining = State.ReRollsRemaining - 1;
			if (IsOwner)
			{
				InvokeServerRpc(ReRollRPC, buildingIds);
			}
			if (IsServer)
			{
				Roll(buildingIds);
			}
		}

		// Host: first roll of every die once the phase banner is (almost) gone.
		private IEnumerator FirstRoll()
		{
			yield return new WaitForSeconds(turnPhase.BannerDuration - FIRST_ROLL_EARLY);
			SortedDictionary<Building.Id, Building>.ValueCollection buildings = Island.grid.Buildings;
			Building.Id[] ids = new Building.Id[buildings.Count];
			int index = 0;
			foreach (Building building in buildings)
			{
				ids[index++] = building.id;
			}
			Roll(ids);
		}

		// Host. RNG: one NextSample(possibleYields) per id that is an active housing building with faces, in id order
		// of the array; anything else gives ZERO without a draw. possibleYields null throws, as the original.
		private void Roll(Building.Id[] buildingIds)
		{
			if (buildingIds.Length == 0)
			{
				return;
			}
			IslandGrid grid = Island.grid;
			(Building.Id building, ResourceAmount result)[] results = new (Building.Id, ResourceAmount)[buildingIds.Length];
			for (int i = 0; i < buildingIds.Length; i++)
			{
				Building.Id id = buildingIds[i];
				Building? buildingOpt = grid.GetBuilding(id);
				ResourceAmount result = ResourceAmount.ZERO;
				if (buildingOpt.HasValue)
				{
					Building building = buildingOpt.GetValueOrDefault();
					if (building.type is BuildingTypeHousing housing && building.Active && housing.possibleYields.Length != 0)
					{
						result = grid.random.NextSample(housing.possibleYields);
					}
				}
				results[i] = (id, result);
			}
			RollResults(results);
		}

		// Clients (not the host): the host's roll of this island with the re-rolls it counted.
		[ClientRPC]
		private void RollResultsRPC((Building.Id building, ResourceAmount result)[] results, int reRollsRemaining)
		{
			if (!IsServer)
			{
				State.ReRollsRemaining = reRollsRemaining;
				RollResults(results);
			}
		}

		// Host relays to everyone; a ZERO result keeps the previous face of that die.
		private void RollResults((Building.Id building, ResourceAmount result)[] results)
		{
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(RollResultsRPC, results, State.ReRollsRemaining);
			}
			Dictionary<Building.Id, ResourceAmount> yields = Yields;
			for (int i = 0; i < results.Length; i++)
			{
				(Building.Id building, ResourceAmount result) = results[i];
				if (result != ResourceAmount.ZERO)
				{
					yields[building] = result;
				}
			}
			ComputeTotalYields();
			onRollResults(results);
		}

		public ResourceAmount Yield(Building.Id buildingId)
		{
			return Yields.TryGetValue(buildingId, out ResourceAmount yield) ? yield : ResourceAmount.ZERO;
		}

		// Dice results + every active producer + Rituals: each active Sorcerer Tower of a non-team-mate island whose
		// owner learnt Rituals adds skullPerSorcererTower disaster points (once per Rituals technology learnt).
		private void ComputeTotalYields()
		{
			ResourceAmount total = ResourceAmount.ZERO;
			foreach (ResourceAmount yield in Yields.Values)
			{
				total += yield;
			}
			Island island = Island;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.Active && building.type is BuildingTypeProducer producer)
				{
					total += producer.Yield(island, building);
				}
			}
			Player owner = Owner;
			foreach (Island other in GameState.islands)
			{
				if (Team.Same(other.Owner, owner))
				{
					continue;
				}
				IList<Technology> technologies = other.statistics.LearntTechnologies;
				for (int t = 0; t < technologies.Count; t++)
				{
					if (!(technologies[t] is RitualsTechnology rituals))
					{
						continue;
					}
					foreach (Building building in other.grid.Buildings)
					{
						if (building.Active && building.type.name == BuildingTypeName.SORCERER_TOWER)
						{
							total += new ResourceAmount { disaster = rituals.skullPerSorcererTower };
						}
					}
				}
			}
			TotalYields = total;
		}

		// Host: the AI's planned harvest replaces the computed one.
		public void SetAIYields(ResourceAmount yields)
		{
			if (Owner.IsAI)
			{
				TotalYields = yields;
			}
		}

		// Host, end of harvest: storage gets the total (clamped by capacity), then the total is cleared.
		public void AddResources()
		{
			Island.statistics.AddResource(TotalYields);
			TotalYields = ResourceAmount.ZERO;
		}

		// Every machine at phase enter: re-rolls = 2 + every learnt AddRollTechnology, no faces yet; host starts the
		// first roll.
		protected override void Reset()
		{
			TotalReRolls = BASE_RE_ROLLS;
			IList<Technology> technologies = Island.statistics.LearntTechnologies;
			for (int i = 0; i < technologies.Count; i++)
			{
				if (technologies[i] is AddRollTechnology addRoll)
				{
					TotalReRolls = TotalReRolls + addRoll.addedRolls;
				}
			}
			ReRollsRemaining = TotalReRolls;
			Yields.Clear();
			ComputeTotalYields();
			if (IsServer)
			{
				StartCoroutine(FirstRoll());
			}
		}

		// Reconnected client: shows the faces already rolled.
		protected override void OnRejoinClient()
		{
			ComputeTotalYields();
			Dictionary<Building.Id, ResourceAmount> yields = Yields;
			(Building.Id building, ResourceAmount result)[] restored = new (Building.Id, ResourceAmount)[yields.Count];
			int index = 0;
			foreach (KeyValuePair<Building.Id, ResourceAmount> pair in yields)
			{
				restored[index++] = (pair.Key, pair.Value);
			}
			onRestore(restored);
		}
	}
}
