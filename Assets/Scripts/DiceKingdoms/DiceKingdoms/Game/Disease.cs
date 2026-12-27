using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Buildings that can be affected (CanAffect, id order) are shuffled once, cut to floor(count x percentage / 100);
	// each becomes sick 100 ms apart (icon 3 above its tile). Nothing (no log) when none is left.
	[Serializable]
	public class Disease : Disaster
	{
		// DoesRiskMoreDisease for many places of one building type (placement search of the computer players). The rules only
		// ask four things about the buildings next to the place, and those do not depend on the place, so they are worked out
		// once per building and kept until a building of the island changes.
		public sealed class RiskSearch
		{
			private const byte KNOWN = 1;

			private const byte HOSPITAL = 2;

			// Not a wall, and a hospital touches it.
			private const byte PASSES_ON_HOSPITAL = 4;

			private const byte CONTAMINATES = 8;

			// Can get sick, but touches nothing yet that contaminates.
			private const byte NOT_AT_RISK_YET = 16;

			private Island island;

			private bool canGetSick;

			private bool contaminates;

			private int width;

			private int version;

			// Per building, at its anchor tile (index y * width + x).
			private byte[] facts;

			public void Start(Island island, BuildingType buildingType)
			{
				IslandGrid grid = island.grid;
				canGetSick = grid.CanGetSick(buildingType);
				contaminates = IsContagious(buildingType);
				if ((object)this.island == island && version == grid.BuildingsVersion)
				{
					return;
				}
				this.island = island;
				version = grid.BuildingsVersion;
				width = grid.size.x;
				int count = grid.size.x * grid.size.y;
				if (facts == null || facts.Length != count)
				{
					facts = new byte[count];
				}
				else
				{
					Array.Clear(facts, 0, count);
				}
			}

			// sides: the tiles next to the building's footprint, relative to its position; the footprint itself is free.
			public bool DoesRiskMoreDisease(int2 position, int2[] sides)
			{
				IslandGrid grid = island.grid;
				Building.Id self = Building.Id.OfPosition(position);
				int around = 0;
				for (int i = 0; i < sides.Length; i++)
				{
					Building.Id? id = grid.BuildingAt(position + sides[i]);
					if (id.HasValue && id.GetValueOrDefault() != self)
					{
						around |= Facts(grid, id.GetValueOrDefault());
					}
				}
				if ((around & HOSPITAL) != 0)
				{
					return false;
				}
				if (canGetSick && (around & PASSES_ON_HOSPITAL) == 0 && (around & CONTAMINATES) != 0)
				{
					return true;
				}
				return contaminates && (around & NOT_AT_RISK_YET) != 0;
			}

			private int Facts(IslandGrid grid, Building.Id id)
			{
				Building building = grid.GetBuilding(id).GetValueOrDefault();
				int2 anchor = building.transform.position;
				int index = anchor.y * width + anchor.x;
				bool inside = grid.IsWithin(anchor);
				if (inside && facts[index] != 0)
				{
					return facts[index];
				}
				int result = KNOWN;
				if (building.type is BuildingTypeHospital)
				{
					result |= HOSPITAL;
				}
				if (!building.type.fortification && TouchesHospital(building, island))
				{
					result |= PASSES_ON_HOSPITAL;
				}
				if (CanContaminate(building, island))
				{
					result |= CONTAMINATES;
				}
				if (grid.CanGetSick(building) && !CanAffect(building, island))
				{
					result |= NOT_AT_RISK_YET;
				}
				if (inside)
				{
					facts[index] = (byte)result;
				}
				return result;
			}
		}

		[Header("Visual")]
		[SerializeField]
		private Transform visualPrefab;

		[Header("Constants")]
		[SerializeField]
		private int percentageAffected;

		public override IEnumerable<int> Execute(GameState gameState, DisasterOccurrence occurrence, Unity.Mathematics.Random random)
		{
			Island island = gameState.Island(occurrence.Target);
			IslandGrid grid = island.grid;
			List<Building> affectedBuildings = new List<Building>();
			foreach (Building building in grid.Buildings)
			{
				if (CanAffect(building, island))
				{
					affectedBuildings.Add(building);
				}
			}
			int keep = percentageAffected * affectedBuildings.Count / 100;
			random.Shuffle(affectedBuildings);
			if (affectedBuildings.Count > keep)
			{
				affectedBuildings.RemoveRange(keep, affectedBuildings.Count - keep);
			}
			if (affectedBuildings.Count == 0)
			{
				yield break;
			}
			yield return 0;

			HostLog(gameState, "{0} {1} ×{2} {3}", occurrence.Source, this, affectedBuildings.Count, occurrence.Target);
			SummaryLog(gameState, occurrence.Target, "{0} ×{1}", this, affectedBuildings.Count);
			for (int i = 0; i < affectedBuildings.Count; i++)
			{
				Building building = affectedBuildings[i];
				yield return 100;
				grid.DisasterAffectBuilding(this, building.id);
				SpawnVisual(visualPrefab, TilePoint(grid, building.transform.position, 3f), Quaternion.identity);
			}
			yield return 100;
		}

		// Spreads sickness: not walls, fixed producers or hospitals, and no hospital touching it.
		public static bool CanContaminate(Building building, Island island)
		{
			return IsContagious(building.type) && !TouchesHospital(building, island);
		}

		private static bool IsContagious(BuildingType type)
		{
			return !type.fortification && !(type is BuildingTypeProducerFixed) && !(type is BuildingTypeHospital);
		}

		private static bool TouchesHospital(Building building, Island island)
		{
			foreach (Building neighbor in island.grid.Neighbors(building))
			{
				if (neighbor.type is BuildingTypeHospital)
				{
					return true;
				}
			}
			return false;
		}

		// Can get sick and touches a building that can contaminate.
		public static bool CanAffect(Building building, Island island)
		{
			if (!island.grid.CanGetSick(building))
			{
				return false;
			}
			foreach (Building neighbor in island.grid.Neighbors(building))
			{
				if (CanContaminate(neighbor, island))
				{
					return true;
				}
			}
			return false;
		}

		// Placing the building would add a disease risk: it can be affected itself, or it can contaminate a
		// sickable neighbour that is not at risk yet.
		public static bool DoesRiskMoreDisease(Building building, Island island)
		{
			if (CanAffect(building, island))
			{
				return true;
			}
			if (!CanContaminate(building, island))
			{
				return false;
			}
			IslandGrid grid = island.grid;
			foreach (Building neighbor in grid.Neighbors(building))
			{
				if (grid.CanGetSick(neighbor) && !CanAffect(neighbor, island))
				{
					return true;
				}
			}
			return false;
		}
	}
}
