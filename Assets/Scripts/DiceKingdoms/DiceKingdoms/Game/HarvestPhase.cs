using System;
using DiceKingdoms.Interface;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Game
{
	// Harvest phase. Host end of phase (lock-step rules, host only): waits until every client acknowledged the end of its
	// harvest animation (harvestEnd), then for every island: AddResources (TotalYields, capacity clamp); then for every
	// island: RepairBuildings and IBuildingTypeUpdateOnHarvest.ApplyHarvest per building (id order).
	public class HarvestPhase : TurnPhase<HarvestData, HarvestIslandState>
	{
		[SerializeField]
		[Header("References")]
		private Acknowledgeable harvestEnd;

		private Action applyDone;

		private Action onHarvestEnd;

		public override void Reset()
		{
			// Built-in Upkeep 1.0.3: the harvest begins, before any yield (the mod's HarvestPhase.Reset prefix).
			DiceKingdoms.Mods.UpkeepFeature.HarvestStarting(GameState);
			harvestEnd.Clear();
		}

		protected override void ApplyChanges(Action done)
		{
			applyDone = done;
			harvestEnd.Reset();
			harvestEnd.onAcknowledged = onHarvestEnd ??= OnHarvestEnd;
		}

		private void OnHarvestEnd()
		{
			foreach (Island island in GameState.islands)
			{
				Data(island).AddResources();
			}
			foreach (Island island in GameState.islands)
			{
				IslandGrid grid = island.grid;
				grid.RepairBuildings();
				foreach (Building building in grid.Buildings)
				{
					if (building.type is IBuildingTypeUpdateOnHarvest update)
					{
						update.ApplyHarvest(island, building);
					}
				}
			}
			Action done = applyDone;
			applyDone = null;
			done();
		}

		public override void Rejoin(Player player)
		{
			base.Rejoin(player);
			if (State == PhaseState.SYNC)
			{
				harvestEnd.Rejoin(player.InitialOwnerId);
			}
		}

		// Clients: ragdolls left under TempEffects go back to their pools.
		public override void Exit()
		{
			base.Exit();
			if (!IsClient)
			{
				return;
			}
			TempEffects tempEffects = TempEffects.Instance;
			if (tempEffects == null)
			{
				return;
			}
			Ragdoll[] ragdolls = tempEffects.GetComponentsInChildren<Ragdoll>();
			for (int i = 0; i < ragdolls.Length; i++)
			{
				Pool.Free(ragdolls[i].gameObject);
			}
		}

		// Local client finished showing the harvest (resources collected): tells the host.
		public void AcknowledgeEnd()
		{
			if (Player.LocalPlayer != null)
			{
				Player.LocalPlayer.Acknowledge(harvestEnd);
			}
		}
	}
}
