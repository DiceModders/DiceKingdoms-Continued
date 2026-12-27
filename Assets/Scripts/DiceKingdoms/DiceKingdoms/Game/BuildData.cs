using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using MLAPI.Messaging;
using Unity.Mathematics;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Game
{
	// Build phase on one island.
	// Planning: the public methods fill an Action and call PlanAction. A previewed island (own island, host's AI islands,
	// team mates, or everything for a defeated spectator) runs DoAction at once; the owner sends the action to the host,
	// the host relays it to every other client; every machine stores it in the island's action list.
	// Lock-step: DoAction (checks + effects) runs on every machine that previews the island; the host runs it for every
	// other island at sync (BuildPhase.ApplyChanges), so the host's result is the one that reaches clients.
	// WIRE: PlanActionRPC(Action) [server, owner only], PlanActionClientRPC(Action), ReceiveResourcesRPC(Player,
	// ResourceAmount) [to the owner], RejoinClientRPC(BuildIslandState).
	public class BuildData : PhaseData<BuildData, BuildIslandState>
	{
		[Serializable]
		public struct MarketOffer
		{
			public Resource resource;

			public int amount;

			public ResourceAmount cost;

			// What one purchase gives before the trade factor.
			public ResourceAmount Result
			{
				get
				{
					ResourceAmount result = ResourceAmount.ZERO;
					result[resource] = amount;
					return result;
				}
			}
		}

		public struct Action
		{
			public enum Type
			{
				REPAIR_BUILDING = 0,
				BURN_BUILDING = 1,
				CLEAN_TILE = 2,
				PLACE_BUILDING = 3,
				PLACE_BUILDING_BULK = 4,
				BUY_RESOURCE = 5,
				LEARN_TECHNOLOGY = 6,
				SEND_RESOURCES = 7,
				RECEIVE_RESOURCES = 8
			}

			public Type type;

			public int2 position;

			public Building.Id buildingId;

			public Building building;

			public Building[] buildings;

			public Resource resource;

			public Technology technology;

			public ResourceAmount resourceAmount;

			public Player player;

			// Debug line written when MiscCommands.DebugBuild is on.
			public string RenderDebug(Island island)
			{
				string detail;
				switch (type)
				{
					case Type.REPAIR_BUILDING:
					case Type.BURN_BUILDING:
					{
						Building? target = island.grid.GetBuilding(buildingId);
						detail = target.HasValue ? target.GetValueOrDefault().type.ToString() ?? string.Empty : "<null>";
						break;
					}
					case Type.CLEAN_TILE:
						detail = string.Format("{0}", island.grid.GetNature(position));
						break;
					case Type.PLACE_BUILDING:
						detail = string.Format("{0}", building.type);
						break;
					case Type.PLACE_BUILDING_BULK:
						detail = string.Format("{0}×{1}", buildings[0].type, buildings.Length);
						break;
					case Type.BUY_RESOURCE:
						detail = string.Format("{0}", resource);
						break;
					case Type.LEARN_TECHNOLOGY:
						detail = string.Format("{0}", technology);
						break;
					case Type.SEND_RESOURCES:
						detail = string.Format("{0}->{1}", resourceAmount, player);
						break;
					case Type.RECEIVE_RESOURCES:
						detail = string.Format("{0}<-{1}", resourceAmount, player);
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
				return string.Format("{0} - {1}", type, detail);
			}
		}

		public ResourceAmount toolCost;

		public int repairToolAmount;

		public MarketOffer[] marketOffers;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Technologies technologies;

		public Action<int2, NatureTile?, ResourceAmount> onCleanTile = (_, _, _) => { };

		private HashSet<BuildingType> upgradables = new HashSet<BuildingType>();

		private HashSet<BuildingType> upgraded = new HashSet<BuildingType>();

		private HashSet<BuildingType> unlockable = new HashSet<BuildingType>();

		// Rebuild: UnlockBuildingTechnology entries per unlocked building type (the original scanned every technology
		// and looked the building type up by name on every Unlocked call).
		private readonly Dictionary<BuildingType, List<Technology>> unlockersByType = new Dictionary<BuildingType, List<Technology>>();

		// Rebuild: NothingToDo is cached until the storage, the learnt technologies, the action list or the
		// university/market ids change (it is read every frame by the ready logic).
		private bool nothingToDoDirty = true;

		private bool nothingToDoCache;

		private int nothingToDoTechnologyCount = -1;

		private System.Action storageChangedHandler;

		public List<Action> Actions => State.Actions;

		// False while anything can still be done: a building type to build, a tool to pay, a market offer (with an active
		// market) or a learnable affordable technology (with an active university).
		public override bool NothingToDo
		{
			get
			{
				int technologyCount = Island.statistics.LearntTechnologies.Count;
				if (nothingToDoDirty || technologyCount != nothingToDoTechnologyCount)
				{
					nothingToDoCache = ComputeNothingToDo();
					nothingToDoTechnologyCount = technologyCount;
					nothingToDoDirty = false;
				}
				return nothingToDoCache;
			}
		}

		public Building.Id? AvailableUniversity { get; private set; }

		public Building.Id? UnavailableUniversity { get; private set; }

		public Building.Id? AvailableMarket { get; private set; }

		public bool CanAffordTool => Island.statistics.HasResource(toolCost);

		public bool ToolsUnlocked => true;

		protected new void Awake()
		{
			base.Awake();
			Technology[] values = technologies.Values;
			for (int i = 0; i < values.Length; i++)
			{
				Technology technology = values[i];
				if (technology is ReplaceBuildings replace)
				{
					upgradables.Add(replace.Base);
					upgraded.Add(replace.Upgraded);
				}
				else if (technology is UnlockBuildingTechnology unlock)
				{
					BuildingType type = unlock.BuildingType;
					if (!unlockersByType.TryGetValue(type, out List<Technology> list))
					{
						list = new List<Technology>(1);
						unlockersByType.Add(type, list);
					}
					list.Add(technology);
				}
			}
			storageChangedHandler = MarkNothingToDoDirty;
			Island.statistics.onStorageChanged += storageChangedHandler;
		}

		protected void OnDestroy()
		{
			if (Island != null && Island.statistics != null)
			{
				Island.statistics.onStorageChanged -= storageChangedHandler;
			}
		}

		private void MarkNothingToDoDirty()
		{
			nothingToDoDirty = true;
		}

		private bool ComputeNothingToDo()
		{
			BuildingType[] types = buildingTypes.Types;
			for (int i = 0; i < types.Length; i++)
			{
				if (CanBuildType(types[i]))
				{
					return false;
				}
			}
			if (CanAffordTool)
			{
				return false;
			}
			if (AvailableMarket.HasValue)
			{
				for (int i = 0; i < marketOffers.Length; i++)
				{
					if (CanAffordMarket(marketOffers[i]))
					{
						return false;
					}
				}
			}
			if (!AvailableUniversity.HasValue)
			{
				return true;
			}
			Statistics statistics = Island.statistics;
			Technology[] values = technologies.Values;
			for (int i = 0; i < values.Length; i++)
			{
				if (statistics.IsTechnologyLearnable(values[i]) && statistics.HasResource(values[i].cost))
				{
					return false;
				}
			}
			return true;
		}

		// Buildable (has a cost), unlocked, allowed by the demo rule (tier < 2 or STORAGE) and affordable.
		private bool CanBuildType(BuildingType buildingType)
		{
			if (!buildingType.IsBuildable || !Unlocked(buildingType))
			{
				return false;
			}
			if (SteamworksInit.IsSteamAndDemo && buildingType.tier >= 2 && buildingType.name != BuildingTypeName.STORAGE)
			{
				return false;
			}
			if (!Island.statistics.HasResource(buildingType.cost))
			{
				return false;
			}
			// Built-in Casino 1.0.2 (CanBuildType postfix): only while its rule is on, a human's island, with a University.
			return !DiceKingdoms.Mods.CasinoType.Is(buildingType) || DiceKingdoms.Mods.CasinoFeature.CanBuild(Island);
		}

		// Host: a client owner's action.
		[ServerRPC(RequireOwnership = true)]
		private void PlanActionRPC(Action action)
		{
			if (!IsOwner)
			{
				PlanAction(action);
			}
		}

		// Clients: an action of this island planned on another machine.
		[ClientRPC]
		private void PlanActionClientRPC(Action action)
		{
			if (!IsServer)
			{
				PlanAction(action);
			}
		}

		// Only while the phase is ACTIVE. A previewed island checks and applies the action first and drops it when it
		// fails. The action is stored after FixAction ran (upgraded type, newly built), and is sent in that form.
		private bool PlanAction(Action action)
		{
			if (turnPhase.State != PhaseState.ACTIVE)
			{
				return false;
			}
			if (Preview && !DoAction(ref action))
			{
				return false;
			}
			if (IsOwner)
			{
				InvokeServerRpc(PlanActionRPC, action);
			}
			if (IsServer)
			{
				InvokeClientRpcOnEveryoneExcept(PlanActionClientRPC, OwnerClientId, action);
			}
			State.Actions.Add(action);
			nothingToDoDirty = true;
			if (IsServer && action.type == Action.Type.SEND_RESOURCES)
			{
				turnPhase.Data(GameState.Island(action.player)).ReceiveResources(Owner, action.resourceAmount);
			}
			return true;
		}

		// Owner of the receiving island: the host forwards a gift sent by another player.
		[ClientRPC]
		private void ReceiveResourcesRPC(Player source, ResourceAmount amount)
		{
			ReceiveResources(source, amount);
		}

		// Owner: plans RECEIVE_RESOURCES (its player field is this island's owner, as in the original); host of a remote
		// owner: forwards to that owner.
		private void ReceiveResources(Player source, ResourceAmount amount)
		{
			if (IsOwner)
			{
				PlanAction(new Action
				{
					type = Action.Type.RECEIVE_RESOURCES,
					resourceAmount = amount,
					player = Owner
				});
			}
			else if (IsServer)
			{
				InvokeClientRpcOnOwner(ReceiveResourcesRPC, source, amount);
			}
			else
			{
				Debug.LogError("Receive Resources called on non-owner and non-server.");
			}
		}

		// Placed building: upgraded type (Guard Tower -> Guard Tower Up) and newly built; bulk: newly built only.
		private void FixAction(ref Action action)
		{
			if (action.building.type != null)
			{
				action.building.type = UpgradedBuildingType(action.building.type);
				action.building.SetNewlyBuilt(GameState.TurnCounter);
			}
			Building[] bulk = action.buildings;
			if (bulk != null)
			{
				int turn = GameState.TurnCounter;
				for (int i = 0; i < bulk.Length; i++)
				{
					bulk[i].SetNewlyBuilt(turn);
				}
			}
		}

		// Lock-step. Checks and applies one action; false leaves everything unchanged.
		public bool DoAction(ref Action action)
		{
			// Built-in mods: a REPAIR_BUILDING on a marked id is a mod build action (ModCore BuildActions); ModCore ran it
			// in a detour before the game's DoAction, so before FixAction and the debug line.
			if (action.type == Action.Type.REPAIR_BUILDING && DiceKingdoms.Mods.ModBuildActions.TryRun(this, action.buildingId, out bool modResult))
			{
				return modResult;
			}
			FixAction(ref action);
			if (MiscCommands.DebugBuild)
			{
				Debug.Log(Island.Owner.UserName + " - " + action.RenderDebug(Island));
			}
			Statistics statistics = Island.statistics;
			IslandGrid grid = Island.grid;
			switch (action.type)
			{
				case Action.Type.REPAIR_BUILDING:
				{
					if (!CanAffordTool)
					{
						return false;
					}
					Building? target = grid.GetBuilding(action.buildingId);
					if (!target.HasValue)
					{
						return false;
					}
					Building building = target.GetValueOrDefault();
					if (building.health >= building.type.health)
					{
						return false;
					}
					statistics.RemoveResource(toolCost);
					grid.RepairBuilding(action.buildingId, repairToolAmount);
					return true;
				}
				case Action.Type.BURN_BUILDING:
				{
					// No type check: burning the Castle is allowed (surrender).
					if (!CanAffordTool || !grid.GetBuilding(action.buildingId).HasValue)
					{
						return false;
					}
					statistics.RemoveResource(toolCost);
					grid.RemoveBuilding(action.buildingId);
					if (UnavailableUniversity.HasValue && UnavailableUniversity.GetValueOrDefault() == action.buildingId)
					{
						UnavailableUniversity = null;
					}
					return true;
				}
				case Action.Type.CLEAN_TILE:
				{
					if (!CanAffordTool || !CanRemoveNature(action.position) && !CanRemoveRemains(action.position))
					{
						return false;
					}
					statistics.RemoveResource(toolCost);
					DoCleanTile(action.position);
					return true;
				}
				case Action.Type.PLACE_BUILDING:
				{
					BuildingType type = action.building.type;
					// Rebuild: a null type is refused (the original threw inside CanBuildType).
					// Built-in mods: the building limit is checked where ModCore's CanBuildType postfix checked it (DoAction only).
					if (type == null || !CanBuildType(type) || !DiceKingdoms.Mods.ModBuildingLimits.AllowsPlacing(Island, type)
						|| !grid.CanPlaceBuilding(action.building))
					{
						return false;
					}
					grid.AddBuilding(action.building);
					statistics.RemoveResource(type.cost);
					if (!UnavailableUniversity.HasValue && type == buildingTypes.university)
					{
						UnavailableUniversity = action.building.id;
					}
					return true;
				}
				case Action.Type.PLACE_BUILDING_BULK:
				{
					Building[] bulk = action.buildings;
					if (bulk.Length == 0)
					{
						return false;
					}
					BuildingType type = bulk[0].type;
					for (int i = 0; i < bulk.Length; i++)
					{
						if (bulk[i].type != type)
						{
							return false;
						}
					}
					if (!CanBuildType(type) || !DiceKingdoms.Mods.ModBuildingLimits.AllowsPlacing(Island, type))
					{
						return false;
					}
					ResourceAmount cost = BulkCount(type, bulk.Length) * type.cost;
					if (!statistics.HasResource(cost))
					{
						return false;
					}
					// Every building against the grid before any is added (not against each other).
					for (int i = 0; i < bulk.Length; i++)
					{
						if (!grid.CanPlaceBuilding(bulk[i]))
						{
							return false;
						}
					}
					for (int i = 0; i < bulk.Length; i++)
					{
						grid.AddBuilding(bulk[i]);
					}
					statistics.RemoveResource(cost);
					return true;
				}
				case Action.Type.BUY_RESOURCE:
				{
					MarketOffer? offerOpt = Offer(action.resource);
					if (!offerOpt.HasValue)
					{
						return false;
					}
					MarketOffer offer = offerOpt.GetValueOrDefault();
					if (!statistics.HasResource(offer.cost))
					{
						return false;
					}
					ResourceStorage storage = statistics.Storage;
					if (storage.capacity[action.resource] <= storage.stored[action.resource])
					{
						return false;
					}
					if (JustPlacedBuilding(action.buildingId))
					{
						return false;
					}
					Building? market = grid.GetBuilding(action.buildingId);
					if (!market.HasValue)
					{
						return false;
					}
					Building marketBuilding = market.GetValueOrDefault();
					if (!marketBuilding.Active || marketBuilding.type == null || marketBuilding.type != buildingTypes.market)
					{
						return false;
					}
					statistics.RemoveResource(offer.cost);
					// The trade factor multiplies what is received, not the price.
					statistics.AddResource(statistics.TradeFactor * offer.Result);
					return true;
				}
				case Action.Type.LEARN_TECHNOLOGY:
				{
					Technology technology = action.technology;
					if (technology == null || !statistics.IsTechnologyLearnable(technology) || !CanAffordTechnology(technology))
					{
						return false;
					}
					if (JustPlacedBuilding(action.buildingId))
					{
						return false;
					}
					Building? university = grid.GetBuilding(action.buildingId);
					if (!university.HasValue)
					{
						return false;
					}
					Building universityBuilding = university.GetValueOrDefault();
					if (!universityBuilding.Active || universityBuilding.type == null || universityBuilding.type != buildingTypes.university)
					{
						return false;
					}
					statistics.RemoveResource(technology.cost);
					statistics.LearnTechnology(technology);
					return true;
				}
				case Action.Type.SEND_RESOURCES:
					if (!statistics.HasResource(action.resourceAmount))
					{
						return false;
					}
					statistics.RemoveResource(action.resourceAmount);
					return true;
				case Action.Type.RECEIVE_RESOURCES:
					statistics.AddResource(action.resourceAmount);
					return true;
				default:
					return false;
			}
		}

		// Remains first (remainsReward), then TREE/ROCK/SCORCHED_EARTH/LAVA (x2 with Double Clean Tile, random picks
		// resolved by the tile position), then the storage gain and onCleanTile.
		private void DoCleanTile(int2 position)
		{
			IslandGrid grid = Island.grid;
			ResourceAmount yield = ResourceAmount.ZERO;
			if (CanRemoveRemains(position))
			{
				Building.Id? remainsId = grid.RemainsAt(position);
				if (remainsId.HasValue)
				{
					Building? remains = grid.GetRemains(remainsId.GetValueOrDefault());
					ResourceAmount reward = remains.HasValue ? remains.GetValueOrDefault().type.remainsReward : ResourceAmount.ZERO;
					yield = reward + yield;
					grid.RemoveBuildingRemains(remainsId.GetValueOrDefault());
				}
			}
			NatureTile? nature = grid.GetNature(position);
			if (nature.HasValue && nature.GetValueOrDefault() <= NatureTile.LAVA)
			{
				CleanTileTool.YieldAmount natureYield = NatureYields(nature);
				if (HasDoubleCleanTile(Island.statistics))
				{
					natureYield = 2 * natureYield;
				}
				yield = yield + natureYield.Resolve(position);
				grid.RemoveNature(position);
			}
			Island.statistics.AddResource(yield);
			onCleanTile?.Invoke(position, nature, yield);
		}

		internal static bool HasDoubleCleanTile(Statistics statistics)
		{
			IList<Technology> learnt = statistics.LearntTechnologies;
			for (int i = 0; i < learnt.Count; i++)
			{
				if (learnt[i] is DoubleCleanTileTechnology)
				{
					return true;
				}
			}
			return false;
		}

		public bool CleanTile(int2 position)
		{
			return PlanAction(new Action { type = Action.Type.CLEAN_TILE, position = position });
		}

		public bool RepairBuilding(Building.Id buildingId)
		{
			return PlanAction(new Action { type = Action.Type.REPAIR_BUILDING, buildingId = buildingId });
		}

		public bool BurnBuilding(Building.Id buildingId)
		{
			return PlanAction(new Action { type = Action.Type.BURN_BUILDING, buildingId = buildingId });
		}

		// TREE 1 wood, ROCK 1 stone, SCORCHED_EARTH 1 disaster point, LAVA 1 random pick, anything else nothing.
		public static CleanTileTool.YieldAmount NatureYields(NatureTile? nature)
		{
			CleanTileTool.YieldAmount yield = CleanTileTool.YieldAmount.ZERO;
			if (!nature.HasValue)
			{
				return yield;
			}
			switch (nature.GetValueOrDefault())
			{
				case NatureTile.TREE:
					yield.resources.wood = 1;
					break;
				case NatureTile.ROCK:
					yield.resources.stone = 1;
					break;
				case NatureTile.SCORCHED_EARTH:
					yield.resources.disaster = 1;
					break;
				case NatureTile.LAVA:
					yield.random = 1;
					break;
			}
			return yield;
		}

		private CleanTileTool.YieldAmount NatureYields(int2 position)
		{
			return NatureYields(Island.grid.GetNature(position));
		}

		public bool PlaceBuilding(Building building)
		{
			return PlanAction(new Action { type = Action.Type.PLACE_BUILDING, building = building });
		}

		public bool PlaceBuildingBulk(Building[] buildings)
		{
			// Built-in mods: a wall group over the building limit is refused when planned (ModCore's PlaceBuildingBulk prefix).
			if (!DiceKingdoms.Mods.ModBuildingLimits.AllowsBulk(Island, buildings))
			{
				return false;
			}
			return PlanAction(new Action { type = Action.Type.PLACE_BUILDING_BULK, buildings = buildings });
		}

		public bool BuyResource(Building.Id marketId, Resource resource)
		{
			return PlanAction(new Action { type = Action.Type.BUY_RESOURCE, buildingId = marketId, resource = resource });
		}

		public bool LearnTechnology(Building.Id universityId, Technology technology)
		{
			return PlanAction(new Action { type = Action.Type.LEARN_TECHNOLOGY, buildingId = universityId, technology = technology });
		}

		public bool SendResources(Player target, ResourceAmount resourceAmount)
		{
			return PlanAction(new Action { type = Action.Type.SEND_RESOURCES, resourceAmount = resourceAmount, player = target });
		}

		// ceil(count / bulkSize), 0 for no building.
		public static int BulkCount(BuildingType buildingType, int count)
		{
			if (count < 1)
			{
				return 0;
			}
			return (count - 1) / buildingType.bulkSize + 1;
		}

		private bool CanRepair(Building.Id buildingId)
		{
			Building? building = Island.grid.GetBuilding(buildingId);
			return building.HasValue && building.GetValueOrDefault().health < building.GetValueOrDefault().type.health;
		}

		private bool CanBurn(Building.Id buildingId)
		{
			return Island.grid.GetBuilding(buildingId).HasValue;
		}

		public bool CanRemoveNature(int2 position)
		{
			NatureTile? nature = Island.grid.GetNature(position);
			return nature.HasValue && nature.GetValueOrDefault() <= NatureTile.LAVA;
		}

		public bool CanRemoveRemains(int2 position)
		{
			return Island.grid.RemainsAt(position).HasValue;
		}

		public bool CanAfford(BuildingType buildingType)
		{
			return Island.statistics.HasResource(buildingType.cost);
		}

		public bool CanAffordBulk(BuildingType buildingType, int count)
		{
			return Island.statistics.HasResource(BulkCount(buildingType, count) * buildingType.cost);
		}

		// Affordable and the bought resource is not full yet.
		public bool CanAffordMarket(MarketOffer offer)
		{
			Statistics statistics = Island.statistics;
			if (!statistics.HasResource(offer.cost))
			{
				return false;
			}
			ResourceStorage storage = statistics.Storage;
			return storage.stored[offer.resource] < storage.capacity[offer.resource];
		}

		public bool CanAffordTechnology(Technology technology)
		{
			return Island.statistics.HasResource(technology.cost);
		}

		// A PLACE_BUILDING (not bulk) of this turn at that id: a Market or University placed this turn is not usable yet.
		public bool JustPlacedBuilding(Building.Id buildingId)
		{
			List<Action> actions = State.Actions;
			for (int i = 0; i < actions.Count; i++)
			{
				Action action = actions[i];
				if (action.type == Action.Type.PLACE_BUILDING && action.building.id == buildingId)
				{
					return true;
				}
			}
			return false;
		}

		public MarketOffer? Offer(Resource resource)
		{
			for (int i = 0; i < marketOffers.Length; i++)
			{
				if (marketOffers[i].resource == resource)
				{
					return marketOffers[i];
				}
			}
			return null;
		}

		// Every UnlockBuildingTechnology for the type learnt; an upgraded type needs a learnt ReplaceBuildings to it and
		// its base type unlocked; a Wonder needs the Wonder Victory lobby setting.
		public bool Unlocked(BuildingType buildingType)
		{
			// Built-in Casino 1.0.2 (Unlocked postfix): unlocked by a University on the island (same answer everywhere: it reads the island).
			if (DiceKingdoms.Mods.CasinoType.Is(buildingType))
			{
				return DiceKingdoms.Mods.CasinoType.HasUniversity(Island.grid);
			}
			Statistics statistics = Island.statistics;
			if (unlockersByType.TryGetValue(buildingType, out List<Technology> unlockers))
			{
				for (int i = 0; i < unlockers.Count; i++)
				{
					if (!statistics.IsTechnologyLearnt(unlockers[i]))
					{
						return false;
					}
				}
			}
			if (upgraded.Contains(buildingType))
			{
				IList<Technology> learnt = statistics.LearntTechnologies;
				for (int i = 0; i < learnt.Count; i++)
				{
					if (learnt[i] is ReplaceBuildings replace && replace.Upgraded == buildingType)
					{
						return Unlocked(replace.Base);
					}
				}
				return false;
			}
			if (buildingType is BuildingTypeWonder && !GameState.LobbySettings.WonderVictory)
			{
				return false;
			}
			return true;
		}

		public bool DemoLocked(BuildingType buildingType)
		{
			return SteamworksInit.IsSteamAndDemo && buildingType.tier > 1 && buildingType.name != BuildingTypeName.STORAGE;
		}

		// First learnt ReplaceBuildings whose base is this type gives its upgraded type.
		public BuildingType UpgradedBuildingType(BuildingType buildingType)
		{
			if (!upgradables.Contains(buildingType))
			{
				return buildingType;
			}
			IList<Technology> learnt = Island.statistics.LearntTechnologies;
			for (int i = 0; i < learnt.Count; i++)
			{
				if (learnt[i] is ReplaceBuildings replace && replace.Base == buildingType)
				{
					return replace.Upgraded;
				}
			}
			return buildingType;
		}

		// Id order, last one wins: an active University is available, an inactive one unavailable; an active Market.
		private void FindAvailableUniversity()
		{
			AvailableUniversity = null;
			UnavailableUniversity = null;
			AvailableMarket = null;
			BuildingType university = buildingTypes.university;
			BuildingType market = buildingTypes.market;
			foreach (Building building in Island.grid.Buildings)
			{
				if (building.type == university)
				{
					if (building.Active)
					{
						AvailableUniversity = building.id;
					}
					else
					{
						UnavailableUniversity = building.id;
					}
				}
				if (building.type == market && building.Active)
				{
					AvailableMarket = building.id;
				}
			}
			nothingToDoDirty = true;
		}

		// Every machine at phase enter.
		protected override void Reset()
		{
			FindAvailableUniversity();
			State.Actions.Clear();
		}

		// Reconnected client: replays the stored actions on a previewed island (on top of the synced island).
		protected override void OnRejoinClient()
		{
			FindAvailableUniversity();
			if (!Preview)
			{
				return;
			}
			List<Action> actions = State.Actions;
			for (int i = 0; i < actions.Count; i++)
			{
				Action action = actions[i];
				DoAction(ref action);
			}
		}
	}
}
