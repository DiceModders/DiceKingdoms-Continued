using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "PowerConstants", menuName = "Dice-Kingdoms/PowerConstants")]
	public class PowerConstants : ScriptableObject
	{
		[Header("Units")]
		public float archer;

		public float bourgeois;

		public float general;

		public float king;

		public float peasant;

		public float priest;

		public float soldier;

		public float sorcerer;

		public float templar;

		public float warlock;

		[Header("Buildings")]
		public float castle;

		public float guardTower;

		public float guardTowerUp;

		public float wall;

		public float UnitPower(Unit.Type unitType)
		{
			switch (unitType)
			{
				case Unit.Type.ARCHER: return archer;
				case Unit.Type.BOURGEOIS: return bourgeois;
				case Unit.Type.GENERAL: return general;
				case Unit.Type.KING: return king;
				case Unit.Type.PEASANT: return peasant;
				case Unit.Type.PRIEST: return priest;
				case Unit.Type.SOLDIER: return soldier;
				case Unit.Type.SORCERER: return sorcerer;
				case Unit.Type.TEMPLAR: return templar;
				case Unit.Type.WARLOCK: return warlock;
				default: throw new ArgumentOutOfRangeException(nameof(unitType), unitType, null);
			}
		}

		public float BuildingPower(BuildingTypeName buildingTypeName)
		{
			switch (buildingTypeName)
			{
				case BuildingTypeName.CASTLE: return castle;
				case BuildingTypeName.GUARD_TOWER: return guardTower;
				case BuildingTypeName.GUARD_TOWER_UP: return guardTowerUp;
				case BuildingTypeName.WALL: return wall;
				default: return 0f;
			}
		}

		// The soldiers that fit in the ships, each as strong as the best unlocked soldier.
		public float AttackPower(Island island)
		{
			int docks = 0;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type.name == BuildingTypeName.DOCK)
				{
					docks++;
				}
			}
			int soldiers = Mathf.Min(island.statistics.Storage.stored.military, docks * island.statistics.ShipCapacity);
			float power = UnitPower(CombatData.SoldierFamilyUnitType(island, Unit.Family.SOLDIER_MELEE));
			if (island.grid.IsSoldierFamilyUnlocked(Unit.Family.SOLDIER_RANGED))
			{
				power = Mathf.Max(power, UnitPower(CombatData.SoldierFamilyUnitType(island, Unit.Family.SOLDIER_RANGED)));
			}
			return power * soldiers;
		}

		// Towers, castle and walls, all soldiers in the order they are deployed, and who lives in active buildings.
		public float DefensePower(Island island)
		{
			float power = 0f;
			foreach (Building building in island.grid.Buildings)
			{
				power += BuildingPower(building.type.name);
				if (building.Active && building.type is BuildingTypeHousing housing)
				{
					power += UnitPower(housing.unitType);
				}
			}
			int remaining = island.statistics.Storage.stored.military;
			foreach (Unit.Family family in CombatPhase.familyDeployOrder)
			{
				int soldiers = Mathf.Min(remaining, CombatPhase.FamilyUnitCap(island, family));
				remaining -= soldiers;
				power += UnitPower(CombatData.SoldierFamilyUnitType(island, family)) * soldiers;
			}
			return power;
		}
	}
}
