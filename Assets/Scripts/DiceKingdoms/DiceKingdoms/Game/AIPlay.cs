using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Game
{
	// Computer players. Runs on the host only: TurnPhase.Sync calls PlayPhase for every AI island when a phase ends,
	// and the moves go through the island's normal phase data (same checks, RPCs and preview as a human's moves).
	// Host only: decisions use GameState.random, the island grid's random and (berserk offset only) UnityEngine.Random,
	// in the original order. LINQ of the original is replaced by loops over reused buffers with the same order and
	// the same float math; nothing that draws a random number is skipped.
	public partial class AIPlay : MonoBehaviour
	{
		private readonly struct BuildOrder
		{
			public Civilization Civilization { get; }

			public Player.AIState.AIStrategy Strategy { get; }

			public Technology[] Technologies { get; }

			public BuildingType[] Buildings { get; }

			public int Weight { get; }

			public string Name { get; }

			public BuildOrder(Civilization civilization, Player.AIState.AIStrategy strategy, Technology[] technologies, BuildingType[] buildings, int weight, string name)
			{
				Civilization = civilization;
				Strategy = strategy;
				Technologies = technologies;
				Buildings = buildings;
				Weight = weight;
				Name = name;
			}
		}

		private const string BUILD_ORDER_PATTERN =
			@"\s*civilization=(\w+)\s+weight=(\d+)\s+strategy=(\w+)\s+name=(\w+)\s*\[\s*technologies\s*\[([^]]*)\]\s*buildings\s*\[([^]]*)\]\s*\]";

		// Farms only this Manhattan distance (or more) from the island centre.
		private const int FARM_MIN_DISTANCE = 15;

		private static HashSet<int2> emptyPositionSet;

		private BuildOrder[] buildOrders;

		private static readonly string STANDARD_BUILD_ORDERS;

		private static readonly string TRAINING_BUILD_ORDERS;

		[SerializeField]
		[Header("References")]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Technologies technologies;

		[SerializeField]
		private Disasters disasters;

		[SerializeField]
		private AIConfiguration configuration;

		[Header("Constants")]
		[SerializeField]
		private string customBuildOrdersPath;

		// Reused buffers (one per purpose, never shared between nested calls).
		private readonly List<Technology> researchBuffer = new List<Technology>();

		private readonly List<BuildingType> placeBuffer = new List<BuildingType>();

		private readonly List<BuildingType> unableToPlace = new List<BuildingType>();

		private readonly HashSet<int2> wonderReservedBuffer = new HashSet<int2>();

		private readonly List<Building> remainsBuffer = new List<Building>();

		private readonly List<Building> towerBuffer = new List<Building>();

		private readonly List<Building> activeBuffer = new List<Building>();

		private readonly List<(Building.Id id, int total)> reRollBuffer = new List<(Building.Id, int)>();

		private readonly List<Building.Id> idBuffer = new List<Building.Id>();

		private readonly List<int2> footprintBuffer = new List<int2>();

		private readonly List<int2> wallBuffer = new List<int2>();

		// Tiles of every building type around its origin (one Shape per orientation), made at its first search.
		private readonly Dictionary<BuildingType, Shape[]> shapesByType = new Dictionary<BuildingType, Shape[]>();

		private readonly Disease.RiskSearch diseaseRisk = new Disease.RiskSearch();

		// The island's tiles for the current search (IslandGrid.PlacementTile, row by row).
		private byte[] tileBuffer;

		private readonly List<Building.Id> dockBuffer = new List<Building.Id>();

		private readonly List<Island> islandBuffer = new List<Island>();

		private readonly List<Building> targetBuffer = new List<Building>();

		private readonly List<Building> sampleBuffer = new List<Building>();

		private readonly List<float> weightBuffer = new List<float>();

		private readonly List<BuildOrder> orderBuffer = new List<BuildOrder>();

		private static readonly Player.AIState.AIStrategy[] Strategies =
			(Player.AIState.AIStrategy[])Enum.GetValues(typeof(Player.AIState.AIStrategy));

		private static readonly Resource[] Resources = (Resource[])Enum.GetValues(typeof(Resource));

		static AIPlay()
		{
			emptyPositionSet = new HashSet<int2>();
			STANDARD_BUILD_ORDERS = STANDARD_BUILD_ORDERS_TEXT;
			Civilization[] civilizations = (Civilization[])Enum.GetValues(typeof(Civilization));
			string[] trainings = new string[civilizations.Length];
			for (int i = 0; i < civilizations.Length; i++)
			{
				trainings[i] = string.Format(TRAINING_BUILD_ORDERS_FORMAT, civilizations[i], civilizations[i], civilizations[i]);
			}
			TRAINING_BUILD_ORDERS = string.Join("\n", trainings);
		}

		// ---------------------------------------------------------------- dispatch

		// Combat is planned here, as in the original (PlayCombat is a separate, unused copy).
		public Player.AIState PlayPhase(IPhaseData data, Player.AIState state)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.AI.Auto();
#endif
			if (data is StartData start)
			{
				return PlayStart(start, state);
			}
			if (data is HarvestData harvest)
			{
				return PlayHarvest(harvest, state);
			}
			if (data is BuildData build)
			{
				return PlayBuild(build, state);
			}
			if (data is CombatData combat)
			{
				PlanAttacks(combat, state, true);
			}
			return state;
		}

		// ---------------------------------------------------------------- start

		// As in the original: every building the start phase still wants, at its first spiral spot; then the build order.
		public Player.AIState PlayStart(StartData data, Player.AIState state)
		{
			BuildingType[] toPlace = data.State.BuildingsToPlace.ToArray();
			for (int i = 0; i < toPlace.Length; i++)
			{
				Building? building = SimpleStartPlace(data.Island, toPlace[i]);
				if (building.HasValue)
				{
					data.PlaceBuilding(building.GetValueOrDefault());
				}
			}
			GameState gameState = data.GameState;
			Player owner = data.Owner;
			Civilization civilization = owner.Skins.Civilization;
			bool wonderVictory = gameState.LobbySettings.wonderVictory.Value;
			int validCount = 0;
			for (int i = 0; i < Strategies.Length; i++)
			{
				if (ValidStrategy(Strategies[i], wonderVictory))
				{
					validCount++;
				}
			}
			Player.AIState.AIStrategy[] validStrategies = new Player.AIState.AIStrategy[validCount];
			validCount = 0;
			for (int i = 0; i < Strategies.Length; i++)
			{
				if (ValidStrategy(Strategies[i], wonderVictory))
				{
					validStrategies[validCount++] = Strategies[i];
				}
			}
			BuildOrder order = SampleBuildOrder(ref gameState.random, civilization, validStrategies);
			Debug.Log(string.Format("AI {0} has strategy {1} and build order {2}", owner.UserName, order.Strategy, order.Name));
			return new Player.AIState(state.Difficulty, order.Strategy, order.Technologies, order.Buildings);
		}

		// WONDER only with the Wonder Victory lobby setting.
		private static bool ValidStrategy(Player.AIState.AIStrategy strategy, bool wonderVictory)
		{
			switch (strategy)
			{
				case Player.AIState.AIStrategy.MILITARY:
					return true;
				case Player.AIState.AIStrategy.WONDER:
					return wonderVictory;
				default:
					throw new ArgumentOutOfRangeException("s", strategy, null);
			}
		}

		// As in the original. Spiral over the grid from its centre; per tile whose ground allows building: one orientation
		// draw from the grid's random, then the 4 orientations from there; farms far from the centre; first spot that
		// does not raise the disease risk and fits.
		public Building? SimpleStartPlace(Island island, BuildingType buildingType)
		{
			IslandGrid grid = island.grid;
			int size = math.max(grid.size.x, grid.size.y);
			int2 half = grid.size / 2;
			int minDistance = GetMinDistance(buildingType);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			foreach (int2 position in SpiralGrid(size))
			{
				if (grid.Ground(position).BlocksBuilding())
				{
					continue;
				}
				GridTransform.Orientation orientation = orientations[grid.random.NextInt(orientations.Length)];
				for (int i = 0; i < orientations.Length; i++)
				{
					Building building = new Building
					{
						type = buildingType,
						transform = new GridTransform(position, orientation),
						health = buildingType.health
					};
					if (math.abs(position.x - half.x) + math.abs(position.y - half.y) >= minDistance
						&& grid.CanPlaceBuilding(building) && !Disease.DoesRiskMoreDisease(building, island))
					{
						return building;
					}
					orientation = orientation.Increment;
				}
			}
			return null;
		}

		// ---------------------------------------------------------------- build orders

		private T ParseEnum<T>(string value) where T : struct
		{
			if (Enum.TryParse(value, out T result))
			{
				return result;
			}
			throw new Exception(string.Format("Unknown {0} `{1}`.", typeof(T), value));
		}

		[CanBeNull]
		private BuildingType ParseBuildingType(string name)
		{
			switch (name)
			{
				case "":
					return null;
				case "house":
					return buildingTypes.house;
				case "cot":
					return buildingTypes.cottage;
				case "church":
					return buildingTypes.church;
				case "farm":
					return buildingTypes.farm;
				case "university":
					return buildingTypes.university;
				case "storage":
					return buildingTypes.storage;
				case "mill":
					return buildingTypes.windmill;
				case "racks":
					return buildingTypes.barracks;
				case "cat":
					return buildingTypes.cathedral;
				case "dock":
					return buildingTypes.dock;
				case "archery":
					return buildingTypes.archeryRange;
				case "land":
					return buildingTypes.landCamp;
				case "fish":
					return buildingTypes.fishingShip;
				case "guard":
					return buildingTypes.guardTower;
				case "market":
					return buildingTypes.market;
				case "wonder":
					return buildingTypes.wonder;
				case "quarry":
					return buildingTypes.stoneQuarry;
				case "lumber":
					return buildingTypes.lumberCamp;
				case "sorcerer":
					return buildingTypes.sorcererTower;
				case "hospital":
					return buildingTypes.hospital;
				default:
					throw new ArgumentOutOfRangeException(nameof(name), name);
			}
		}

		// Split on single whitespace characters; empty pieces give no building.
		private BuildingType[] BuildingsFromString(string stringBuildings)
		{
			string[] names = Regex.Split(stringBuildings, @"\s");
			List<BuildingType> result = new List<BuildingType>(names.Length);
			for (int i = 0; i < names.Length; i++)
			{
				BuildingType buildingType = ParseBuildingType(names[i]);
				if (buildingType != null)
				{
					result.Add(buildingType);
				}
			}
			return result.ToArray();
		}

		private Technology[] TechnologiesFromString(string stringTechnologies)
		{
			string[] names = Regex.Split(stringTechnologies.Trim(), @"\s+");
			List<Technology> result = new List<Technology>(names.Length);
			for (int i = 0; i < names.Length; i++)
			{
				if (!string.IsNullOrWhiteSpace(names[i]))
				{
					result.Add(technologies.Get(ParseEnum<TechnologyName>(names[i])));
				}
			}
			return result.ToArray();
		}

		// As in the original: custom-build-orders.txt (working directory) when it exists, else the built-in text (the
		// training text in the tutorial and the Steam demo; the rebuild has no tutorial).
		private void InitBuildOrders()
		{
			string text;
			if (File.Exists(customBuildOrdersPath))
			{
				text = File.ReadAllText(customBuildOrdersPath);
			}
			else if (!SteamworksInit.IsSteamAndDemo)
			{
				text = STANDARD_BUILD_ORDERS;
			}
			else
			{
				text = TRAINING_BUILD_ORDERS;
			}
			// Built-in mods (ModCore BuildOrders, host-only AI): the mod civilizations' own blocks (civilization= their number).
			text += DiceKingdoms.Mods.ModCivilizations.ExtraBuildOrders();
			MatchCollection matches = Regex.Matches(text, BUILD_ORDER_PATTERN);
			BuildOrder[] orders = new BuildOrder[matches.Count];
			for (int i = 0; i < orders.Length; i++)
			{
				GroupCollection groups = matches[i].Groups;
				Civilization civilization = ParseEnum<Civilization>(groups[1].ToString());
				Player.AIState.AIStrategy strategy = ParseEnum<Player.AIState.AIStrategy>(groups[3].ToString());
				Technology[] orderTechnologies = TechnologiesFromString(groups[5].ToString());
				BuildingType[] orderBuildings = BuildingsFromString(groups[6].ToString());
				int weight = int.Parse(groups[2].ToString());
				orders[i] = new BuildOrder(civilization, strategy, orderTechnologies, orderBuildings, weight, groups[4].ToString());
			}
			buildOrders = orders;
			Debug.Log(string.Format("Loaded {0} build orders.", buildOrders.Length));
		}

		// As in the original: orders of the civilization with an allowed strategy, one drawn weighted by Weight.
		private BuildOrder SampleBuildOrder(ref Unity.Mathematics.Random random, Civilization civilization, Player.AIState.AIStrategy[] validStrategies)
		{
			if (buildOrders == null)
			{
				InitBuildOrders();
			}
			List<BuildOrder> matching = orderBuffer;
			matching.Clear();
			for (int i = 0; i < buildOrders.Length; i++)
			{
				BuildOrder order = buildOrders[i];
				if (order.Civilization == civilization && Array.IndexOf(validStrategies, order.Strategy) >= 0)
				{
					matching.Add(order);
				}
			}
			if (matching.Count == 0 && (int)civilization > 4)
			{
				// Built-in mods (ModCore SampleBuildOrder prefix): a mod civilization without orders of its own plays its look-alike's.
				Civilization looks = DiceKingdoms.Mods.ModCivilizations.LooksOf((int)civilization);
				for (int i = 0; i < buildOrders.Length; i++)
				{
					BuildOrder order = buildOrders[i];
					if (order.Civilization == looks && Array.IndexOf(validStrategies, order.Strategy) >= 0)
					{
						matching.Add(order);
					}
				}
			}
			if (matching.Count == 0)
			{
				throw new Exception(string.Format("No build order matching civilization={0}, strategies={1}", civilization,
					string.Join<Player.AIState.AIStrategy>(",", validStrategies)));
			}
			List<float> weights = weightBuffer;
			weights.Clear();
			for (int i = 0; i < matching.Count; i++)
			{
				weights.Add(matching[i].Weight);
			}
			return matching[WeightedIndex(ref random, weights)];
		}

		// RandomExtensions.NextWeightedSample on precomputed scores: total summed in double, one NextFloat, walk.
		private static int WeightedIndex(ref Unity.Mathematics.Random random, List<float> weights)
		{
			int count = weights.Count;
			double total = 0;
			for (int i = 0; i < count; i++)
			{
				total += weights[i];
			}
			float remaining = random.NextFloat() * (float)total;
			for (int i = 0; i < count; i++)
			{
				float weight = weights[i];
				if (remaining <= weight)
				{
					return i;
				}
				remaining -= weight;
			}
			return count - 1;
		}

		// ---------------------------------------------------------------- harvest

		// As in the original. Up to TotalReRolls times: dodge a bad predicted disaster (re-roll up to 5 dice without a
		// disaster point, lowest yield total first), else during the first turns re-roll by strategy / for food. Then
		// the passive caps, the hammer floor and the difficulty's yield multipliers (HarvestData.SetAIYields).
		public Player.AIState PlayHarvest(HarvestData data, Player.AIState state)
		{
			Island island = data.Island;
			IslandGrid grid = island.grid;
			int population = grid.Population;
			List<Building> activeBuildings = activeBuffer;
			activeBuildings.Clear();
			foreach (Building building in grid.Buildings)
			{
				if (building.Active && building.type is BuildingTypeHousing)
				{
					activeBuildings.Add(building);
				}
			}
			GameState gameState = data.GameState;
			for (int i = 0; i < data.TotalReRolls; i++)
			{
				ResourceStorage storage = island.statistics.Storage;
				Disaster disaster = gameState.disastersPhase.Disaster(storage.stored.disaster + data.TotalYields.disaster, out int count);
				if (disaster != null && count >= 1 && IsDisasterToDodge(gameState, disaster, state))
				{
					data.ReRoll(DodgeReRoll(data, activeBuildings));
					continue;
				}
				if (gameState.TurnCounter < configuration.turnCountLimit)
				{
					storage = island.statistics.Storage;
					int food = storage.stored.food + data.TotalYields.food;
					Building.Id[] reRoll;
					if (food > math.min(storage.capacity.food, population))
					{
						reRoll = GetReRollByStrategy(data, activeBuildings, state);
					}
					else
					{
						reRoll = FoodReRoll(data, activeBuildings, state);
					}
					if (reRoll.Length != 0)
					{
						data.ReRoll(reRoll);
					}
				}
			}
			bool passive = state.Difficulty == Player.AIState.DifficultyLevel.PASSIVE;
			LimitYields(data, Resource.MILITARY, passive ? 0.5f : (float?)null);
			LimitYields(data, Resource.CULTURE, passive ? 1.5f : (float?)null);
			ResourceAmount yields = data.TotalYields;
			yields.hammer = math.max(2 - island.statistics.Storage.stored.hammer, yields.hammer);
			data.SetAIYields(yields);
			yields = data.TotalYields;
			AIConfiguration.ResourceFactors multiplier = configuration.Difficulty(state.Difficulty).harvestMultiplier;
			for (int i = 0; i < Resources.Length; i++)
			{
				Resource resource = Resources[i];
				float product = yields[resource] * multiplier[resource];
				yields[resource] = (int)Math.Round((double)product);
			}
			data.SetAIYields(yields);
			return state;
		}

		// Plague, Disease after the first turns, Pirates for a WONDER AI, Revolt for a MILITARY AI.
		private bool IsDisasterToDodge(GameState gameState, Disaster disaster, Player.AIState state)
		{
			if (disaster == disasters.disease && gameState.TurnCounter > configuration.turnCountLimit)
			{
				return true;
			}
			return disaster == disasters.plague
				|| (state.Strategy == Player.AIState.AIStrategy.WONDER && disaster == disasters.pirates)
				|| (state.Strategy == Player.AIState.AIStrategy.MILITARY && disaster == disasters.revolt);
		}

		// Dice without a disaster point, stably ordered by yield total, the first 5.
		private Building.Id[] DodgeReRoll(HarvestData data, List<Building> activeBuildings)
		{
			List<(Building.Id id, int total)> candidates = reRollBuffer;
			candidates.Clear();
			for (int i = 0; i < activeBuildings.Count; i++)
			{
				Building.Id id = activeBuildings[i].id;
				ResourceAmount yield = data.Yield(id);
				if (yield.disaster != 0)
				{
					continue;
				}
				int total = yield.Total;
				// Stable insertion (OrderBy keeps the input order of equal keys).
				int at = candidates.Count;
				while (at > 0 && candidates[at - 1].total > total)
				{
					at--;
				}
				candidates.Insert(at, (id, total));
			}
			int take = math.min(5, candidates.Count);
			Building.Id[] ids = new Building.Id[take];
			for (int i = 0; i < take; i++)
			{
				ids[i] = candidates[i].id;
			}
			return ids;
		}

		// Food short: every Cottage die that rolled no food, then the strategy's dice.
		private Building.Id[] FoodReRoll(HarvestData data, List<Building> activeBuildings, Player.AIState state)
		{
			List<Building.Id> ids = idBuffer;
			ids.Clear();
			BuildingType cottage = buildingTypes.cottage;
			for (int i = 0; i < activeBuildings.Count; i++)
			{
				Building building = activeBuildings[i];
				if ((object)building.type == cottage && data.Yield(building.id).food == 0)
				{
					ids.Add(building.id);
				}
			}
			Building.Id[] byStrategy = GetReRollByStrategy(data, activeBuildings, state);
			for (int i = 0; i < byStrategy.Length; i++)
			{
				ids.Add(byStrategy[i]);
			}
			return ids.Count == 0 ? Array.Empty<Building.Id>() : ids.ToArray();
		}

		// As in the original: a MILITARY AI re-rolls every Barracks die with less than 3 military; a WONDER AI nothing.
		private Building.Id[] GetReRollByStrategy(HarvestData data, Building[] activeBuildings, Player.AIState state)
		{
			if (state.Strategy != Player.AIState.AIStrategy.MILITARY)
			{
				return Array.Empty<Building.Id>();
			}
			int count = 0;
			for (int i = 0; i < activeBuildings.Length; i++)
			{
				if (IsWeakBarracks(data, activeBuildings[i]))
				{
					count++;
				}
			}
			Building.Id[] ids = new Building.Id[count];
			count = 0;
			for (int i = 0; i < activeBuildings.Length; i++)
			{
				if (IsWeakBarracks(data, activeBuildings[i]))
				{
					ids[count++] = activeBuildings[i].id;
				}
			}
			return ids;
		}

		private Building.Id[] GetReRollByStrategy(HarvestData data, List<Building> activeBuildings, Player.AIState state)
		{
			if (state.Strategy != Player.AIState.AIStrategy.MILITARY)
			{
				return Array.Empty<Building.Id>();
			}
			int count = 0;
			for (int i = 0; i < activeBuildings.Count; i++)
			{
				if (IsWeakBarracks(data, activeBuildings[i]))
				{
					count++;
				}
			}
			if (count == 0)
			{
				return Array.Empty<Building.Id>();
			}
			Building.Id[] ids = new Building.Id[count];
			count = 0;
			for (int i = 0; i < activeBuildings.Count; i++)
			{
				if (IsWeakBarracks(data, activeBuildings[i]))
				{
					ids[count++] = activeBuildings[i].id;
				}
			}
			return ids;
		}

		private bool IsWeakBarracks(HarvestData data, Building building)
		{
			return (object)building.type == buildingTypes.barracks && data.Yield(building.id).military < 3;
		}

		// As in the original: the resource gain is cut so stored + gain stays within factor x the
		// highest stored amount of a non-defeated human island (no human island: no cap).
		private void LimitYields(HarvestData data, Resource resource, float? factorOpt)
		{
			if (!factorOpt.HasValue)
			{
				return;
			}
			bool any = false;
			int best = 0;
			foreach (Island island in data.GameState.islands)
			{
				Player owner = island.Owner;
				if (owner.IsDefeated || owner.IsAI)
				{
					continue;
				}
				int stored = island.statistics.Storage.stored[resource];
				if (!any || stored > best)
				{
					best = stored;
					any = true;
				}
			}
			if (!any)
			{
				return;
			}
			int limit = (int)(best * factorOpt.GetValueOrDefault());
			int own = data.Island.statistics.Storage.stored[resource];
			ResourceAmount yields = data.TotalYields;
			if (yields[resource] + own <= limit)
			{
				return;
			}
			yields[resource] = math.max(0, limit - data.Island.statistics.Storage.stored[resource]);
			data.SetAIYields(yields);
		}

		// ---------------------------------------------------------------- build

		// As in the original. Research (needs an active University; list order; stops at the first learnable one it cannot
		// afford), then CleanRemains, CleanSorcererTower, BuildAndClean, UseMarket, BuildAndClean. The shortened lists
		// are the AI's plan for the next build phase.
		public Player.AIState PlayBuild(BuildData data, Player.AIState state)
		{
			List<Technology> technologiesToResearch = researchBuffer;
			technologiesToResearch.Clear();
			technologiesToResearch.AddRange(state.TechnologiesToResearch);
			List<BuildingType> buildingToPlace = placeBuffer;
			buildingToPlace.Clear();
			buildingToPlace.AddRange(state.BuildingToPlace);
			if (MiscCommands.DebugBuild)
			{
				LogBuildPlan(data, technologiesToResearch, buildingToPlace);
			}
			Building? university = FindActiveBuilding(data, buildingTypes.university);
			if (university.HasValue)
			{
				Building.Id universityId = university.GetValueOrDefault().id;
				Statistics statistics = data.Island.statistics;
				for (int index = 0; index < technologiesToResearch.Count; index++)
				{
					Technology technology = technologiesToResearch[index];
					if (!statistics.IsTechnologyLearnable(technology))
					{
						continue;
					}
					if (!data.CanAffordTechnology(technology))
					{
						break;
					}
					AssertAction(data, BuildData.Action.Type.LEARN_TECHNOLOGY, data.LearnTechnology(universityId, technology));
					technologiesToResearch.RemoveAt(index);
					index--;
				}
			}
			CleanRemains(data, state, buildingToPlace);
			CleanSorcererTower(data, buildingToPlace);
			BuildAndClean(data, state, buildingToPlace);
			UseMarket(data, state);
			BuildAndClean(data, state, buildingToPlace);
			return new Player.AIState(state.Difficulty, state.Strategy, technologiesToResearch.ToArray(), buildingToPlace.ToArray());
		}

		private void LogBuildPlan(BuildData data, List<Technology> technologiesToResearch, List<BuildingType> buildingToPlace)
		{
			GameState gameState = data.GameState;
			Player owner = data.Owner;
			List<Player> players = gameState.Players;
			for (int i = 0; i < players.Count; i++)
			{
				if (players[i].IsAI)
				{
					if (players[i] == owner)
					{
						Debug.Log(string.Format("-- Turn {0} --", gameState.TurnCounter));
					}
					break;
				}
			}
			ResourceAmount stored = data.Island.statistics.Storage.stored;
			Debug.Log(string.Format("{0} - has resources: w={1} s={2} g={3} h={4}", owner.UserName, stored.wood, stored.stone, stored.gold, stored.hammer));
			int place = math.min(math.max(configuration.topBuildingCountToPlace + 6, 0), buildingToPlace.Count);
			Debug.Log(owner.UserName + " - want to place: " + string.Join(", ", buildingToPlace.GetRange(0, place)));
			Debug.Log(owner.UserName + " - want to research: " + string.Join(", ", technologiesToResearch.GetRange(0, math.min(2, technologiesToResearch.Count))));
		}

		// As in the original: a failed AI action throws (with the actions planned so far).
		private void AssertAction(BuildData data, BuildData.Action.Type type, bool success)
		{
			if (success)
			{
				return;
			}
			List<BuildData.Action> actions = data.Actions;
			string[] lines = new string[actions.Count];
			for (int i = 0; i < lines.Length; i++)
			{
				lines[i] = actions[i].RenderDebug(data.Island);
			}
			throw new Exception(string.Format("AI {0} failed executing action {1}. Previous actions: \n{2}", data.Owner.UserName, type,
				string.Join("\n", lines)));
		}

		private void CleanTile(BuildData data, int2 position)
		{
			AssertAction(data, BuildData.Action.Type.CLEAN_TILE, data.CleanTile(position));
		}

		private void RepairBuilding(BuildData data, Building.Id buildingId)
		{
			AssertAction(data, BuildData.Action.Type.REPAIR_BUILDING, data.RepairBuilding(buildingId));
		}

		private void BurnBuilding(BuildData data, Building.Id buildingId)
		{
			AssertAction(data, BuildData.Action.Type.BURN_BUILDING, data.BurnBuilding(buildingId));
		}

		private void PlaceBuilding(BuildData data, Building building)
		{
			AssertAction(data, BuildData.Action.Type.PLACE_BUILDING, data.PlaceBuilding(building));
		}

		private void PlaceBuildingBulk(BuildData data, Building[] buildings)
		{
			AssertAction(data, BuildData.Action.Type.PLACE_BUILDING_BULK, data.PlaceBuildingBulk(buildings));
		}

		private void BuyResource(BuildData data, Building.Id marketId, Resource resource)
		{
			AssertAction(data, BuildData.Action.Type.BUY_RESOURCE, data.BuyResource(marketId, resource));
		}

		private void LearnTechnology(BuildData data, Building.Id universityId, Technology technology)
		{
			AssertAction(data, BuildData.Action.Type.LEARN_TECHNOLOGY, data.LearnTechnology(universityId, technology));
		}

		// As in the original: cleans the tile; remains of a building (not a Sorcerer Tower) put that type at the front of
		// the build list, so destroyed buildings are rebuilt first.
		private void CleanTileAndPlanRebuild(BuildData data, int2 position, List<BuildingType> buildingToPlace)
		{
			IslandGrid grid = data.Island.grid;
			BuildingType rebuild = null;
			Building.Id? remainsId = grid.RemainsAt(position);
			if (remainsId.HasValue)
			{
				Building? remains = grid.GetRemains(remainsId.GetValueOrDefault());
				if (remains.HasValue)
				{
					rebuild = remains.GetValueOrDefault().type;
				}
			}
			CleanTile(data, position);
			if (rebuild != null && (object)rebuild != buildingTypes.sorcererTower)
			{
				buildingToPlace.Insert(0, rebuild);
			}
		}

		// As in the original. Rubber band: the AI only picks a building while its building score + the cost fits under the
		// best human score x limitBuildingScore. Guard Towers only when its defense is below the strongest enemy attack
		// x defensiveness. A WONDER AI first reserves a Wonder spot. While hammers last: place what is ready, else clean
		// one nature tile (stop when there is nothing to clean).
		private void BuildAndClean(BuildData data, Player.AIState state, List<BuildingType> buildingToPlace)
		{
			Island own = data.Island;
			GameState gameState = data.GameState;
			AIConfiguration.DifficultyLevelConfiguration difficulty = configuration.Difficulty(state.Difficulty);
			int? bestHumanScore = null;
			foreach (Island island in gameState.islands)
			{
				if (island.Owner.IsAI)
				{
					continue;
				}
				int? score = BuildingScore(data, island);
				if (score.HasValue && (!bestHumanScore.HasValue || score.GetValueOrDefault() > bestHumanScore.GetValueOrDefault()))
				{
					bestHumanScore = score;
				}
			}
			int? limitBuildingScore = bestHumanScore.HasValue
				? (int)(bestHumanScore.GetValueOrDefault() * difficulty.limitBuildingScore)
				: (int?)null;
			bool needDefenses = false;
			bool anyEnemy = false;
			float bestAttack = 0f;
			foreach (Island island in gameState.islands)
			{
				if ((object)island == own || island.Owner.IsDefeated)
				{
					continue;
				}
				float attack = GetAttackScore(island);
				if (!anyEnemy || attack > bestAttack)
				{
					bestAttack = attack;
				}
				anyEnemy = true;
			}
			if (anyEnemy)
			{
				needDefenses = DefenseScore(own) < bestAttack * difficulty.defensiveness;
			}
			HashSet<int2> wonderReserved = emptyPositionSet;
			if (state.Strategy == Player.AIState.AIStrategy.WONDER)
			{
				(Building, ResourceAmount)? wonderSpot = WhereToPlaceBuilding(data, buildingTypes.wonder, emptyPositionSet);
				if (wonderSpot.HasValue)
				{
					wonderReserved = wonderReservedBuffer;
					wonderReserved.Clear();
					Building wonder = wonderSpot.GetValueOrDefault().Item1;
					int2[] local = wonder.type.localPositions;
					for (int i = 0; i < local.Length; i++)
					{
						wonderReserved.Add(wonder.transform.Transform(local[i]));
					}
				}
			}
			while (own.statistics.Storage.stored.hammer >= 1)
			{
				unableToPlace.Clear();
				int? buildingScore = BuildingScore(data, own);
				BuildingType item;
				while ((item = ReadyToBuild(data, buildingToPlace, needDefenses, limitBuildingScore, buildingScore)) != null)
				{
					if (PlaceBuildingSomewhere(data, item, wonderReserved, buildingToPlace))
					{
						buildingToPlace.Remove(item);
					}
					else
					{
						if (MiscCommands.DebugBuild)
						{
							Debug.Log(string.Format("{0} - unable to place {1}", data.Owner.UserName, item));
						}
						unableToPlace.Add(item);
					}
				}
				if (!CleanNature(data))
				{
					return;
				}
			}
		}

		// As in the original: cost totals of the island's single (not bulk) buildings, plus for
		// another island the buildings it placed in this build phase; null for a defeated owner.
		private static int? BuildingScore(BuildData data, Island island)
		{
			if (island.Owner.IsDefeated)
			{
				return null;
			}
			int score = 0;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type.bulkSize == 1)
				{
					score += building.type.cost.Total;
				}
			}
			if ((object)island != data.Island)
			{
				List<BuildData.Action> actions = data.GameState.buildPhase.Data(island).Actions;
				for (int i = 0; i < actions.Count; i++)
				{
					if (actions[i].type == BuildData.Action.Type.PLACE_BUILDING)
					{
						score += actions[i].building.type.cost.Total;
					}
				}
			}
			return score;
		}

		// As in the original. When this AI already wins: only a Guard Tower. Else the first
		// topBuildingCountToPlace of the list that pass the Guard Tower rule, are unlocked and were not tried this round;
		// of those the first affordable, not demo-locked one under the rubber band.
		[CanBeNull]
		private BuildingType ReadyToBuild(BuildData data, List<BuildingType> buildingToPlace, bool needDefenses, int? limitBuildingScore, int? buildingScore)
		{
			WinPhase.WinState? win = data.GameState.winPhase.CheckWin();
			if (win.HasValue)
			{
				Player winner = win.GetValueOrDefault().winner;
				if (winner != null && winner == data.Owner)
				{
					BuildingType guardTower = buildingTypes.guardTower;
					return IsReady(data, guardTower, limitBuildingScore, buildingScore) ? guardTower : null;
				}
			}
			int top = configuration.topBuildingCountToPlace;
			int taken = 0;
			for (int i = 0; i < buildingToPlace.Count && taken < top; i++)
			{
				BuildingType buildingType = buildingToPlace[i];
				if ((object)buildingType == buildingTypes.guardTower && !needDefenses)
				{
					continue;
				}
				if (!data.Unlocked(buildingType) || unableToPlace.Contains(buildingType))
				{
					continue;
				}
				taken++;
				if (IsReady(data, buildingType, limitBuildingScore, buildingScore))
				{
					return buildingType;
				}
			}
			return null;
		}

		private static bool IsReady(BuildData data, BuildingType buildingType, int? limitBuildingScore, int? buildingScore)
		{
			if (!data.CanAfford(buildingType) || data.DemoLocked(buildingType))
			{
				return false;
			}
			// Built-in mods: a building at its limit is not picked (ModCore's CanAfford postfix, which the original's ReadyToBuild asks).
			if (!DiceKingdoms.Mods.ModBuildingLimits.AllowsPlacing(data.Island, buildingType))
			{
				return false;
			}
			if (!limitBuildingScore.HasValue || !buildingScore.HasValue)
			{
				return true;
			}
			return buildingType.cost.Total + buildingScore.GetValueOrDefault() <= limitBuildingScore.GetValueOrDefault();
		}

		// As in the original, where nothing calls it either.
		private bool WillWinNextTurn(BuildData data)
		{
			WinPhase.WinState? win = data.GameState.winPhase.CheckWin();
			if (!win.HasValue)
			{
				return false;
			}
			Player winner = win.GetValueOrDefault().winner;
			return winner != null && winner == data.Owner;
		}

		// As in the original. True once a spot was found and paid for, even if the placement action itself failed (the
		// action failure throws in AssertAction).
		private bool PlaceBuildingSomewhere(BuildData data, BuildingType buildingType, HashSet<int2> wonderReserved, List<BuildingType> buildingToPlace)
		{
			(Building, ResourceAmount)? spot = WhereToPlaceBuilding(data, buildingType, wonderReserved);
			if (!spot.HasValue)
			{
				return false;
			}
			(Building building, ResourceAmount cost) = spot.GetValueOrDefault();
			if (!data.Island.statistics.HasResource(cost))
			{
				return false;
			}
			PlaceBuildingAt(data, building, GetWallsThickness(buildingType), buildingToPlace);
			return true;
		}

		// As in the original. Spiral over the whole grid from its centre. Per tile whose ground allows the building's
		// origin: one orientation draw from the grid's random, then the 4 orientations from there. Farms far from the
		// centre, no extra disease risk, a possible total cost (building + cleaning + wall ring). Best spot: most
		// proximity, then lower cost total; a building type with proximity and best proximity 0 is not placed.
		// Rebuild, same choice and same random draws:
		// - Once the best possible result is found for a type without proximity (cost total = the bare cost, cleaning and
		//   walls never cheaper than free), the remaining tiles only draw their orientation (the big-grid hang of the original).
		// - The checks have no side effects, so their order is free: cost and proximity first (one look at a byte per tile),
		//   the dearer disease check only where its answer matters: a spot that would become the best one or end the tile.
		private (Building, ResourceAmount)? WhereToPlaceBuilding(BuildData data, BuildingType buildingType, HashSet<int2> wonderReserved)
		{
			Island island = data.Island;
			IslandGrid grid = island.grid;
			int2 gridSize = grid.size;
			int size = math.max(gridSize.x, gridSize.y);
			int2 half = gridSize / 2;
			int minDistance = GetMinDistance(buildingType);
			bool hasProximity = HasProximity(buildingType);
			bool avoidDisease = AvoidsDisease(data, buildingType);
			ResourceAmount toolCost = data.toolCost;
			BuildingType wallType = buildingTypes.wall;
			ResourceAmount baseCost = buildingType.cost;
			int baseTotal = baseCost.Total;
			bool extrasNeverNegative = toolCost.Total >= 0 && wallType.cost.Total >= 0;
			Shape[] shapes = ShapesOf(buildingType);
			HashSet<int2> reserved = buildingType is BuildingTypeWonder ? emptyPositionSet : wonderReserved;
			byte outside = ReadTiles(grid, buildingType, reserved);
			if (avoidDisease)
			{
				diseaseRisk.Start(island, buildingType);
			}
			byte[] tiles = tileBuffer;
			byte originBlocked = ContainsZero(buildingType.localPositionsInWater) ? IslandGrid.PlacementTile.BLOCKS_WATER : IslandGrid.PlacementTile.BLOCKS_LAND;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			bool found = false;
			bool settled = false;
			Building best = default;
			ResourceAmount bestCost = default;
			int bestProximity = 0;
			foreach (int2 position in SpiralGrid(size))
			{
				if ((Tile(tiles, gridSize, position, outside, reserved) & originBlocked) != 0)
				{
					continue;
				}
				GridTransform.Orientation orientation = orientations[grid.random.NextInt(orientations.Length)];
				if (settled)
				{
					continue;
				}
				if (math.abs(position.x - half.x) + math.abs(position.y - half.y) < minDistance)
				{
					continue;
				}
				for (int i = 0; i < orientations.Length; i++)
				{
					GridTransform.Orientation tried = orientation;
					orientation = orientation.Increment;
					Shape shape = shapes[(int)tried.value];
					if (!Fits(shape, tiles, gridSize, position, outside, reserved, out int toClean, out int walls))
					{
						continue;
					}
					ResourceAmount cost = toClean * toolCost + baseCost + BuildData.BulkCount(wallType, walls) * wallType.cost;
					int proximity = hasProximity ? Serving(shape, tiles, gridSize, position, outside) : 0;
					bool better = !found || bestProximity < proximity || (proximity == bestProximity && cost.Total < bestCost.Total);
					bool endsTile = cost == baseCost && !hasProximity;
					if (!better && !endsTile)
					{
						continue;
					}
					if (avoidDisease && diseaseRisk.DoesRiskMoreDisease(position, shape.sides))
					{
						continue;
					}
					if (better)
					{
						found = true;
						best = new Building
						{
							type = buildingType,
							transform = new GridTransform(position, tried),
							health = buildingType.health
						};
						bestCost = cost;
						bestProximity = proximity;
					}
					if (endsTile)
					{
						break;
					}
				}
				if (found && !hasProximity && extrasNeverNegative && bestCost.Total == baseTotal)
				{
					settled = true;
				}
			}
			if (!found || (hasProximity && bestProximity == 0))
			{
				return null;
			}
			return (best, bestCost);
		}

		private static bool ContainsZero(int2[] positions)
		{
			for (int i = 0; i < positions.Length; i++)
			{
				if (positions[i].x == 0 && positions[i].y == 0)
				{
					return true;
				}
			}
			return false;
		}

		// As in the original: wall ring thickness around the placed building.
		private int GetWallsThickness(BuildingType buildingType)
		{
			BuildingTypes types = buildingTypes;
			if ((object)buildingType == types.cathedral || (object)buildingType == types.market || (object)buildingType == types.storage
				|| (object)buildingType == types.university || (object)buildingType == types.windmill)
			{
				return 1;
			}
			return (object)buildingType == types.wonder ? 2 : 0;
		}

		private int GetMinDistance(BuildingType buildingType)
		{
			return (object)buildingType == buildingTypes.farm ? FARM_MIN_DISTANCE : 0;
		}

		// As in the original: first building of the type that is active and (unless accepted) not placed this phase.
		private Building? FindActiveBuilding(BuildData data, BuildingType buildingType, bool acceptJustPlaced = false)
		{
			foreach (Building building in data.Island.grid.Buildings)
			{
				if ((object)building.type == buildingType && building.Active && (acceptJustPlaced || !data.JustPlacedBuilding(building.id)))
				{
					return building;
				}
			}
			return null;
		}

		// As in the original: with an active Market, a MILITARY AI tries (gold - 10) times to buy military, a WONDER AI
		// (gold - 15) times to buy hammers, each try only while that resource is below capacity.
		private void UseMarket(BuildData data, Player.AIState state)
		{
			Building? market = FindActiveBuilding(data, buildingTypes.market);
			if (!market.HasValue)
			{
				return;
			}
			Building.Id marketId = market.GetValueOrDefault().id;
			Statistics statistics = data.Island.statistics;
			int gold = statistics.Storage.stored.gold;
			switch (state.Strategy)
			{
				case Player.AIState.AIStrategy.MILITARY:
					for (int i = 0; i < gold - 10; i++)
					{
						ResourceStorage storage = statistics.Storage;
						if (storage.stored.military < storage.capacity.military)
						{
							BuyResource(data, marketId, Resource.MILITARY);
						}
					}
					break;
				case Player.AIState.AIStrategy.WONDER:
					for (int i = 0; i < gold - 15; i++)
					{
						ResourceStorage storage = statistics.Storage;
						if (storage.stored.hammer < storage.capacity.hammer)
						{
							BuyResource(data, marketId, Resource.HAMMER);
						}
					}
					break;
			}
		}

		// As in the original, where nothing calls it either (PlayBuild researches itself).
		private void UseUniversity(BuildData data, Player.AIState state, List<Technology> technologiesToResearch)
		{
			Building? university = FindActiveBuilding(data, buildingTypes.university);
			if (!university.HasValue)
			{
				return;
			}
			Statistics statistics = data.Island.statistics;
			for (int index = 0; index < technologiesToResearch.Count; index++)
			{
				Technology technology = technologiesToResearch[index];
				if (!statistics.IsTechnologyLearnable(technology))
				{
					continue;
				}
				if (!data.CanAffordTechnology(technology))
				{
					return;
				}
				LearnTechnology(data, university.GetValueOrDefault().id, technology);
				technologiesToResearch.RemoveAt(index);
				index--;
			}
		}

		// As in the original: every remains while hammers last (not Sorcerer Towers); remains on lava count against the
		// difficulty's maxLavaToClean for this phase.
		private void CleanRemains(BuildData data, Player.AIState state, List<BuildingType> buildingToPlace)
		{
			IslandGrid grid = data.Island.grid;
			Statistics statistics = data.Island.statistics;
			List<Building> remains = remainsBuffer;
			remains.Clear();
			foreach (Building building in grid.BuildingRemains)
			{
				remains.Add(building);
			}
			int lavaCleaned = 0;
			for (int i = 0; i < remains.Count; i++)
			{
				BuildingType type = remains[i].type;
				int2 position = remains[i].transform.position;
				if (statistics.Storage.stored.hammer == 0)
				{
					return;
				}
				if ((object)type == buildingTypes.sorcererTower)
				{
					continue;
				}
				NatureTile? nature = grid.GetNature(position);
				if (nature.HasValue && nature.GetValueOrDefault() == NatureTile.LAVA)
				{
					if (configuration.Difficulty(state.Difficulty).maxLavaToClean <= lavaCleaned)
					{
						continue;
					}
					lavaCleaned++;
				}
				CleanTileAndPlanRebuild(data, position, buildingToPlace);
			}
		}

		// As in the original: Sorcerer Towers after the first sorcererTowerLimit (grid order) are burnt while hammers last,
		// a House goes to the front of the build list for each.
		private void CleanSorcererTower(BuildData data, List<BuildingType> buildingToPlace)
		{
			List<Building> towers = towerBuffer;
			towers.Clear();
			foreach (Building building in data.Island.grid.Buildings)
			{
				if ((object)building.type == buildingTypes.sorcererTower)
				{
					towers.Add(building);
				}
			}
			int limit = configuration.sorcererTowerLimit;
			if (towers.Count <= limit)
			{
				return;
			}
			Statistics statistics = data.Island.statistics;
			for (int i = limit; i < towers.Count; i++)
			{
				if (statistics.Storage.stored.hammer > 0)
				{
					BurnBuilding(data, towers[i].id);
					buildingToPlace.Insert(0, buildingTypes.house);
				}
			}
		}

		// As in the original: one tile per call. Needs a hammer and room for wood or stone. Rock when stone <= wood, else
		// tree; spiral from the centre, first such tile with no producer of that nature on its 4 sides.
		private bool CleanNature(BuildData data)
		{
			Statistics statistics = data.Island.statistics;
			ResourceStorage storage = statistics.Storage;
			if (storage.stored.hammer < 1)
			{
				return false;
			}
			if (storage.stored.stone == storage.capacity.stone && storage.stored.wood == storage.capacity.wood)
			{
				return false;
			}
			NatureTile nature = storage.stored.stone <= storage.stored.wood ? NatureTile.ROCK : NatureTile.TREE;
			IslandGrid grid = data.Island.grid;
			int size = math.max(grid.size.x, grid.size.y);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			foreach (int2 position in SpiralGrid(size))
			{
				NatureTile? tile = grid.GetNature(position);
				if (!tile.HasValue || tile.GetValueOrDefault() != nature)
				{
					continue;
				}
				bool usedByProducer = false;
				for (int i = 0; i < orientations.Length && !usedByProducer; i++)
				{
					Building.Id? neighborId = grid.BuildingAt(position + orientations[i].Direction);
					if (!neighborId.HasValue)
					{
						continue;
					}
					Building? neighbor = grid.GetBuilding(neighborId.GetValueOrDefault());
					if (neighbor.HasValue && neighbor.GetValueOrDefault().type is BuildingTypeProducerNature producer && producer.NatureTile == nature)
					{
						usedByProducer = true;
					}
				}
				if (!usedByProducer)
				{
					CleanTile(data, position);
					return true;
				}
			}
			return false;
		}

		// Spiral over a size x size square starting at its centre ((size - 1) / 2 on both axes).
		public static SpiralGrid.Enumerable SpiralGrid(int size)
		{
			int c = (size - 1) / 2;
			return Game.SpiralGrid.Enumerate(new int2(c, c), size);
		}

		// As in the original: never for a Wonder, only during the first turns.
		private bool AvoidsDisease(IPhaseData data, BuildingType buildingType)
		{
			return !(buildingType is BuildingTypeWonder) && data.GameState.TurnCounter <= configuration.turnCountLimit;
		}

		// Fills footprintBuffer with the building's tiles (Positions order, duplicates dropped like ToHashSet).
		private List<int2> Footprint(Building building)
		{
			List<int2> footprint = footprintBuffer;
			footprint.Clear();
			int2[] local = building.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				int2 position = building.transform.Transform(local[i]);
				if (!Contains(footprint, position))
				{
					footprint.Add(position);
				}
			}
			return footprint;
		}

		private static bool Contains(List<int2> positions, int2 position)
		{
			for (int i = 0; i < positions.Count; i++)
			{
				int2 p = positions[i];
				if (p.x == position.x && p.y == position.y)
				{
					return true;
				}
			}
			return false;
		}

		// A building type's tiles relative to its origin in one orientation. Every list without duplicates.
		private sealed class Shape
		{
			public int2[] footprint;

			// Per footprint tile: stands in water.
			public bool[] inWater;

			// The wall ring: up to GetWallsThickness away from a footprint tile (diagonals too), not in the footprint.
			public int2[] ring;

			// On the 4 sides of the footprint, not in it.
			public int2[] sides;
		}

		private Shape[] ShapesOf(BuildingType buildingType)
		{
			if (!shapesByType.TryGetValue(buildingType, out Shape[] shapes))
			{
				GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
				shapes = new Shape[orientations.Length];
				for (int i = 0; i < shapes.Length; i++)
				{
					shapes[(int)orientations[i].value] = MakeShape(buildingType, orientations[i]);
				}
				shapesByType.Add(buildingType, shapes);
			}
			return shapes;
		}

		private Shape MakeShape(BuildingType buildingType, GridTransform.Orientation orientation)
		{
			Building building = new Building { type = buildingType, transform = new GridTransform(int2.zero, orientation) };
			List<int2> footprint = Footprint(building);
			bool[] inWater = new bool[footprint.Count];
			List<int2> ring = new List<int2>();
			List<int2> sides = new List<int2>();
			int thickness = GetWallsThickness(buildingType);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int i = 0; i < footprint.Count; i++)
			{
				int2 position = footprint[i];
				inWater[i] = building.IsWaterPosition(position);
				for (int dy = -thickness; dy <= thickness; dy++)
				{
					for (int dx = -thickness; dx <= thickness; dx++)
					{
						AddOutside(ring, footprint, new int2(position.x + dx, position.y + dy));
					}
				}
				for (int o = 0; o < orientations.Length; o++)
				{
					AddOutside(sides, footprint, position + orientations[o].Direction);
				}
			}
			return new Shape { footprint = footprint.ToArray(), inWater = inWater, ring = ring.ToArray(), sides = sides.ToArray() };
		}

		private static void AddOutside(List<int2> positions, List<int2> footprint, int2 position)
		{
			if (!Contains(footprint, position) && !Contains(positions, position))
			{
				positions.Add(position);
			}
		}

		// Fills tileBuffer for one search; returns the byte of every tile outside the grid. SERVES = the tile counts for the
		// type's proximity, as in the original: water for a land extension, the amplified building for an amplifier, the nature
		// for a nature producer.
		private byte ReadTiles(IslandGrid grid, BuildingType buildingType, HashSet<int2> reserved)
		{
			byte outside = grid.ReadPlacementTiles(ref tileBuffer);
			byte[] tiles = tileBuffer;
			int2 size = grid.size;
			foreach (int2 position in reserved)
			{
				if (grid.IsWithin(position))
				{
					tiles[position.y * size.x + position.x] |= IslandGrid.PlacementTile.RESERVED;
				}
			}
			if (buildingType is BuildingTypeLandExtension)
			{
				grid.MarkWater(tiles, IslandGrid.PlacementTile.SERVES);
				outside |= IslandGrid.PlacementTile.SERVES;
			}
			else if (buildingType is BuildingTypeProducerAmplifier amplifier)
			{
				BuildingType amplified = amplifier.AmplifiedBuildingType;
				foreach (Building building in grid.Buildings)
				{
					if ((object)building.type != amplified)
					{
						continue;
					}
					int2[] local = amplified.localPositions;
					for (int i = 0; i < local.Length; i++)
					{
						int2 position = building.transform.Transform(local[i]);
						if (grid.IsWithin(position))
						{
							tiles[position.y * size.x + position.x] |= IslandGrid.PlacementTile.SERVES;
						}
					}
				}
			}
			else if (buildingType is BuildingTypeProducerNature producer)
			{
				grid.MarkNature(tiles, producer.NatureTile, IslandGrid.PlacementTile.SERVES);
			}
			return outside;
		}

		private static byte Tile(byte[] tiles, int2 size, int2 position, byte outside, HashSet<int2> reserved)
		{
			if ((uint)position.x < (uint)size.x && (uint)position.y < (uint)size.y)
			{
				return tiles[position.y * size.x + position.x];
			}
			return reserved.Contains(position) ? (byte)(outside | IslandGrid.PlacementTile.RESERVED) : outside;
		}

		// As in the original. False when a footprint tile is taken, has the wrong ground, is reserved for the Wonder, or has
		// nature that cannot be cleaned, or when a wall tile's ground blocks building. Else what the spot costs beside the
		// building: tiles to clean (nature or remains, one tool each) and walls (free tiles around, not cliff / water rock).
		// (The original also tests the Wonder's tiles in the wall ring, but on the footprint tile, which is never reserved there.)
		private static bool Fits(Shape shape, byte[] tiles, int2 size, int2 position, byte outside, HashSet<int2> reserved, out int toClean, out int walls)
		{
			const byte landBlocked = IslandGrid.PlacementTile.TAKEN | IslandGrid.PlacementTile.BLOCKS_LAND | IslandGrid.PlacementTile.RESERVED
				| IslandGrid.PlacementTile.UNCLEANABLE;
			const byte waterBlocked = IslandGrid.PlacementTile.TAKEN | IslandGrid.PlacementTile.BLOCKS_WATER | IslandGrid.PlacementTile.RESERVED
				| IslandGrid.PlacementTile.UNCLEANABLE;
			toClean = 0;
			walls = 0;
			int2[] footprint = shape.footprint;
			bool[] inWater = shape.inWater;
			for (int i = 0; i < footprint.Length; i++)
			{
				byte tile = Tile(tiles, size, position + footprint[i], outside, reserved);
				if ((tile & (inWater[i] ? waterBlocked : landBlocked)) != 0)
				{
					return false;
				}
				if ((tile & IslandGrid.PlacementTile.TO_CLEAN) != 0)
				{
					toClean++;
				}
			}
			int2[] ring = shape.ring;
			for (int i = 0; i < ring.Length; i++)
			{
				byte tile = Tile(tiles, size, position + ring[i], outside, reserved);
				if ((tile & (IslandGrid.PlacementTile.TAKEN | IslandGrid.PlacementTile.NO_WALL)) != 0)
				{
					continue;
				}
				if ((tile & IslandGrid.PlacementTile.BLOCKS_LAND) != 0)
				{
					return false;
				}
				if ((tile & IslandGrid.PlacementTile.TO_CLEAN) != 0)
				{
					toClean++;
				}
				walls++;
			}
			return true;
		}

		private static bool HasProximity(BuildingType buildingType)
		{
			return buildingType is BuildingTypeLandExtension || buildingType is BuildingTypeProducerAmplifier || buildingType is BuildingTypeProducerNature;
		}

		// As in the original: tiles next to the footprint (not in it) that serve the type.
		private static int Serving(Shape shape, byte[] tiles, int2 size, int2 position, byte outside)
		{
			int count = 0;
			int2[] sides = shape.sides;
			for (int i = 0; i < sides.Length; i++)
			{
				if ((Tile(tiles, size, position + sides[i], outside, emptyPositionSet) & IslandGrid.PlacementTile.SERVES) != 0)
				{
					count++;
				}
			}
			return count;
		}

		// As in the original: cleans the footprint, places the building, then the wall ring (cleaning under it) in one
		// bulk placement.
		private void PlaceBuildingAt(BuildData data, Building building, int wallsThickness, List<BuildingType> buildingToPlace)
		{
			IslandGrid grid = data.Island.grid;
			List<int2> footprint = Footprint(building);
			for (int i = 0; i < footprint.Count; i++)
			{
				int2 position = footprint[i];
				NatureTile? nature = grid.GetNature(position);
				if ((nature.HasValue && nature.GetValueOrDefault().BlocksBuilding()) || grid.RemainsAt(position).HasValue)
				{
					CleanTileAndPlanRebuild(data, position, buildingToPlace);
				}
			}
			PlaceBuilding(data, building);
			List<int2> walls = wallBuffer;
			walls.Clear();
			for (int i = 0; i < footprint.Count; i++)
			{
				int2 position = footprint[i];
				for (int dy = -wallsThickness; dy <= wallsThickness; dy++)
				{
					for (int dx = -wallsThickness; dx <= wallsThickness; dx++)
					{
						int2 wall = new int2(position.x + dx, position.y + dy);
						if (Contains(walls, wall) || Contains(footprint, wall) || grid.BuildingAt(wall).HasValue)
						{
							continue;
						}
						GroundTile ground = grid.Ground(wall);
						if (ground == GroundTile.INNER_CLIFF || ground == GroundTile.WATER_ROCK)
						{
							continue;
						}
						NatureTile? nature = grid.GetNature(wall);
						if ((nature.HasValue && nature.GetValueOrDefault().BlocksBuilding()) || grid.RemainsAt(wall).HasValue)
						{
							CleanTileAndPlanRebuild(data, wall, buildingToPlace);
						}
						walls.Add(wall);
					}
				}
			}
			if (walls.Count == 0)
			{
				return;
			}
			BuildingType wallType = buildingTypes.wall;
			Building[] wallBuildings = new Building[walls.Count];
			for (int i = 0; i < wallBuildings.Length; i++)
			{
				wallBuildings[i] = new Building
				{
					type = wallType,
					health = wallType.health,
					transform = new GridTransform(walls[i], GridTransform.Orientation.EAST)
				};
			}
			// Built-in mods: a wall ring that would go over the wall limit is left out (same as ModCore 1.3.3); the building stays.
			if (!DiceKingdoms.Mods.ModBuildingLimits.AllowsBulk(data.Island, wallBuildings))
			{
				return;
			}
			PlaceBuildingBulk(data, wallBuildings);
		}

		// ---------------------------------------------------------------- combat

		// Not called by the original either (PlayPhase plans combat itself). Always sends
		// melee soldiers.
		public Player.AIState PlayCombat(CombatData data, Player.AIState state)
		{
			PlanAttacks(data, state, false);
			return state;
		}

		// The original's combat plan: no attack for a passive AI, without soldiers or free docks.
		// ships = min(free docks, soldiers / ship capacity), targets = max(1, ships / shipPerBuilding); ships are spread
		// over the targets (the first ones get one more), one free dock each, a full ship (or the rest) per plan; a
		// soldier rest with a dock left goes to the last target. Family (PlayPhase): ranged when unlocked, unless
		// Templars are learnt without Warlocks; melee otherwise.
		private void PlanAttacks(CombatData data, Player.AIState state, bool chooseFamily)
		{
			if (state.Difficulty == Player.AIState.DifficultyLevel.PASSIVE || data.UnDeployedUnits == 0)
			{
				return;
			}
			List<Building.Id> docks = dockBuffer;
			docks.Clear();
			docks.AddRange(data.AvailableDocks);
			if (docks.Count == 0)
			{
				return;
			}
			Statistics statistics = data.Island.statistics;
			int ships = math.min(docks.Count, data.UnDeployedUnits / statistics.ShipCapacity);
			int targetCount = math.max(1, ships / configuration.shipPerBuilding);
			(Island, Building[])? target = GetWarTarget(data, state, targetCount);
			if (!target.HasValue)
			{
				return;
			}
			(Island island, Building[] buildings) = target.GetValueOrDefault();
			if (buildings.Length == 0)
			{
				return;
			}
			Unit.Family family = Unit.Family.SOLDIER_MELEE;
			if (chooseFamily && data.IsSoldierFamilyUnlocked(Unit.Family.SOLDIER_RANGED)
				&& (statistics.IsTechnologyLearnt(technologies.warlocks) || !statistics.IsTechnologyLearnt(technologies.templars)))
			{
				family = Unit.Family.SOLDIER_RANGED;
			}
			int perTarget = ships / buildings.Length;
			int extra = ships % buildings.Length;
			int dock = 0;
			for (int j = 0; j < buildings.Length; j++)
			{
				int count = (j < extra ? 1 : 0) + perTarget;
				for (int k = 0; k < count; k++)
				{
					PlanShip(data, island, buildings[j], family, docks[dock++]);
				}
			}
			if (data.UnDeployedUnits > 0 && dock < docks.Count)
			{
				PlanShip(data, island, buildings[buildings.Length - 1], family, docks[dock]);
			}
		}

		private static void PlanShip(CombatData data, Island island, Building target, Unit.Family family, Building.Id dock)
		{
			int units = math.min(data.UnDeployedUnits, data.Island.statistics.ShipCapacity);
			(Unit.Family, int)[] unitCounts = { (family, units) };
			data.PlanAttack(new CombatData.AttackPlan(island, target.transform.position, target.id, unitCounts, dock));
		}

		// As in the original. Stop a winner of another team (their Castle, or the Wonder for a wonder win). Else the islands
		// of other teams whose defense <= own attack x aggressiveness and whose development >= (1 - r^2) x the best
		// development (r = NextFloat), one drawn weighted exp((development - defense) / attackScoreRandomness). After
		// turn turnCountBerserk + Random.Range(-1, 3): its Castles; before: targetMaxCount draws (with repeats)
		// weighted exp(pillage total / 0.7) among buildings that are no farm, wall, castle, tower, Wonder.
		private (Island, Building[])? GetWarTarget(CombatData data, Player.AIState state, int targetMaxCount)
		{
			GameState gameState = data.GameState;
			Player owner = data.Owner;
			WinPhase.WinState? win = gameState.winPhase.CheckWin();
			if (win.HasValue)
			{
				Player winner = win.GetValueOrDefault().winner;
				if (winner != null)
				{
					WinPhase.WinState.Reason reason = win.GetValueOrDefault().reason;
					if (!Team.Same(winner, owner))
					{
						Island winnerIsland = gameState.Island(winner);
						List<Building> pool = sampleBuffer;
						pool.Clear();
						foreach (Building building in winnerIsland.grid.Buildings)
						{
							if ((object)building.type == buildingTypes.castle
								|| ((object)building.type == buildingTypes.wonder && reason == WinPhase.WinState.Reason.WONDER))
							{
								pool.Add(building);
							}
						}
						Building pick = pool[gameState.random.NextInt(pool.Count)];
						return (winnerIsland, new[] { pick });
					}
				}
			}
			Island own = data.Island;
			float attackScore = GetAttackScore(own);
			float r = gameState.random.NextFloat();
			double rSquared = Math.Pow(r, 2.0);
			bool anyEnemy = false;
			float bestDevelopment = 0f;
			foreach (Island island in gameState.islands)
			{
				if (Team.Same(island.Owner, owner))
				{
					continue;
				}
				float development = DevelopmentScore(island);
				if (!anyEnemy || development > bestDevelopment)
				{
					bestDevelopment = development;
				}
				anyEnemy = true;
			}
			if (!anyEnemy)
			{
				throw new InvalidOperationException("Sequence contains no elements");
			}
			float developmentScoreThreshold = (1f - (float)rSquared) * bestDevelopment;
			if (MiscCommands.DebugAttack)
			{
				Debug.Log(string.Format("-- {0} attack={1} developmentThreshold={2} --", owner.UserName, attackScore, developmentScoreThreshold));
				foreach (Island island in gameState.islands)
				{
					if (!Team.Same(island.Owner, owner))
					{
						Debug.Log(string.Format("  + {0} defense={1} development={2}", island.Owner.UserName, DefenseScore(island), DevelopmentScore(island)));
					}
				}
			}
			float aggressiveness = configuration.Difficulty(state.Difficulty).aggressiveness;
			List<Island> candidates = islandBuffer;
			candidates.Clear();
			foreach (Island island in gameState.islands)
			{
				if (Team.Same(island.Owner, owner) || owner.IsDefeated)
				{
					continue;
				}
				if (attackScore * aggressiveness < DefenseScore(island))
				{
					continue;
				}
				if (developmentScoreThreshold <= DevelopmentScore(island))
				{
					candidates.Add(island);
				}
			}
			if (MiscCommands.DebugAttack)
			{
				string[] names = new string[candidates.Count];
				for (int i = 0; i < names.Length; i++)
				{
					names[i] = candidates[i].Owner.UserName;
				}
				Debug.Log("Selected " + string.Join(", ", names));
			}
			if (candidates.Count == 0)
			{
				return null;
			}
			List<float> weights = weightBuffer;
			weights.Clear();
			for (int i = 0; i < candidates.Count; i++)
			{
				Island island = candidates[i];
				weights.Add((float)Math.Exp((DevelopmentScore(island) - DefenseScore(island)) / configuration.attackScoreRandomness));
			}
			Island targetIsland = candidates[WeightedIndex(ref gameState.random, weights)];
			int berserkOffset = UnityEngine.Random.Range(-1, 3);
			List<Building> targets = targetBuffer;
			targets.Clear();
			if (gameState.TurnCounter > configuration.turnCountBerserk + berserkOffset)
			{
				foreach (Building building in targetIsland.grid.Buildings)
				{
					if ((object)building.type == buildingTypes.castle)
					{
						targets.Add(building);
					}
				}
				return (targetIsland, targets.ToArray());
			}
			BuildingTypes types = buildingTypes;
			foreach (Building building in targetIsland.grid.Buildings)
			{
				BuildingType type = building.type;
				if ((object)type != types.farm && (object)type != types.wall && (object)type != types.castle && (object)type != types.guardTower
					&& (object)type != types.guardTowerUp && (object)type != types.wonder && (object)type != types.sorcererTower)
				{
					targets.Add(building);
				}
			}
			if (targets.Count == 0)
			{
				return null;
			}
			weights.Clear();
			for (int i = 0; i < targets.Count; i++)
			{
				weights.Add((float)Math.Exp(targets[i].type.pillageReward.Total / 0.7f));
			}
			Building[] chosen = new Building[math.max(targetMaxCount, 0)];
			for (int i = 0; i < chosen.Length; i++)
			{
				chosen[i] = targets[WeightedIndex(ref gameState.random, weights)];
			}
			return (targetIsland, chosen);
		}

		// As in the original: stored wood/stone/gold/hammer/culture x storedResourcesFactor +
		// cost totals of the non-wall buildings x builtResourcesFactor.
		private float DevelopmentScore(Island x)
		{
			int built = 0;
			BuildingType wall = buildingTypes.wall;
			foreach (Building building in x.grid.Buildings)
			{
				if ((object)building.type != wall)
				{
					built += building.type.cost.Total;
				}
			}
			ResourceAmount stored = x.statistics.Storage.stored;
			int storedTotal = stored.culture + stored.wood + stored.stone + stored.gold + stored.hammer;
			return storedTotal * configuration.storedResourcesFactor + built * configuration.builtResourcesFactor;
		}

		// As in the original: Warlocks (with ranged unlocked) > Templars > archers (ranged unlocked) > soldiers.
		private float SoldierFactor(Island x)
		{
			Statistics statistics = x.statistics;
			if (x.grid.IsSoldierFamilyUnlocked(Unit.Family.SOLDIER_RANGED) && statistics.IsTechnologyLearnt(technologies.warlocks))
			{
				return configuration.sorcererFactor;
			}
			if (statistics.IsTechnologyLearnt(technologies.templars))
			{
				return configuration.templarFactor;
			}
			return x.grid.IsSoldierFamilyUnlocked(Unit.Family.SOLDIER_RANGED) ? configuration.archerFactor : configuration.soldierFactor;
		}

		// As in the original: (requireShipFactor x min(military, ship capacity x docks) + (1 - requireShipFactor) x military)
		// x SoldierFactor.
		private float GetAttackScore(Island island)
		{
			float soldierFactor = SoldierFactor(island);
			float requireShipFactor = configuration.requireShipFactor;
			int military = island.statistics.Storage.stored.military;
			int docks = 0;
			BuildingType dock = buildingTypes.dock;
			foreach (Building building in island.grid.Buildings)
			{
				if ((object)building.type == dock)
				{
					docks++;
				}
			}
			int shipped = math.min(military, island.statistics.ShipCapacity * docks);
			return (shipped * requireShipFactor + (1f - requireShipFactor) * island.statistics.Storage.stored.military) * soldierFactor;
		}

		// As in the original: military x SoldierFactor + Guard Towers, upgraded Guard Towers, walls, active population and
		// Castles times their factors.
		private float DefenseScore(Island x)
		{
			float soldierFactor = SoldierFactor(x);
			int military = x.statistics.Storage.stored.military;
			int guardTowers = 0;
			int guardTowersUp = 0;
			int walls = 0;
			int castles = 0;
			BuildingTypes types = buildingTypes;
			foreach (Building building in x.grid.Buildings)
			{
				BuildingType type = building.type;
				if ((object)type == types.guardTower)
				{
					guardTowers++;
				}
				if ((object)type == types.guardTowerUp)
				{
					guardTowersUp++;
				}
				if ((object)type == types.wall)
				{
					walls++;
				}
				if ((object)type == types.castle)
				{
					castles++;
				}
			}
			int population = x.grid.ActivePopulation;
			AIConfiguration c = configuration;
			float score = military * soldierFactor + guardTowers * c.guardTowerFactor + guardTowersUp * c.towerUpgradeFactor
				+ walls * c.wallFactor + population * c.inhabitantFactor;
			return castles * c.castleFactor + score;
		}
	}
}
