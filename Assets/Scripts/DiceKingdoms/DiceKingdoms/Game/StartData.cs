using System.Collections.Generic;
using MLAPI.Messaging;

namespace DiceKingdoms.Game
{
	// Start phase ("Settle") on one island: the player places castle, 3 cottages, farm and dock, each exactly once.
	// Lock-step: the checks of PlaceBuilding; WIRE: PlaceBuildingRPC / PlaceBuildingOtherClientRPC (Building).
	public class StartData : PhaseData<StartData, StartIslandState>
	{
		public BuildingTypes buildingTypes;

		public List<BuildingType> BuildingsToPlace => State.BuildingsToPlace;

		public List<Building> PlacedBuildings => State.PlacedBuildings;

		public BuildingType NextBuildingType
		{
			get
			{
				List<BuildingType> toPlace = BuildingsToPlace;
				return toPlace.Count < 1 ? null : toPlace[0];
			}
		}

		public override bool NothingToDo => BuildingsToPlace.Count == 0;

		// Host: a client placed a building on its island.
		[ServerRPC(RequireOwnership = true)]
		private void PlaceBuildingRPC(Building building)
		{
			if (!IsOwner)
			{
				PlaceBuilding(building);
			}
		}

		// Clients: the host relays a placement made by another player.
		[ClientRPC]
		private void PlaceBuildingOtherClientRPC(Building building)
		{
			if (!IsServer)
			{
				PlaceBuilding(building);
			}
		}

		public void PlaceBuilding(Building building)
		{
			if (turnPhase.State != PhaseState.ACTIVE)
			{
				return;
			}
			building.SetNewlyBuilt(GameState.TurnCounter);
			if (!Island.grid.CanPlaceBuilding(building))
			{
				return;
			}
			if (!BuildingsToPlace.Remove(building.type))
			{
				return;
			}
			if (IsOwner)
			{
				InvokeServerRpc(PlaceBuildingRPC, building);
			}
			if (IsServer)
			{
				InvokeClientRpcOnEveryoneExcept(PlaceBuildingOtherClientRPC, OwnerClientId, building);
			}
			PlacedBuildings.Add(building);
			if (Preview)
			{
				Island.grid.AddBuilding(building);
			}
		}

		protected override void Reset()
		{
			List<BuildingType> toPlace = BuildingsToPlace;
			toPlace.Clear();
			PlacedBuildings.Clear();
			toPlace.Add(buildingTypes.castle);
			toPlace.Add(buildingTypes.cottage);
			toPlace.Add(buildingTypes.cottage);
			toPlace.Add(buildingTypes.cottage);
			toPlace.Add(buildingTypes.farm);
			toPlace.Add(buildingTypes.dock);
		}

		// A reconnected client shows its own (or previewed) placements again.
		protected override void OnRejoinClient()
		{
			if (!Preview)
			{
				return;
			}
			List<Building> placed = PlacedBuildings;
			for (int i = 0; i < placed.Count; i++)
			{
				Island.grid.AddBuilding(placed[i]);
			}
		}
	}
}
