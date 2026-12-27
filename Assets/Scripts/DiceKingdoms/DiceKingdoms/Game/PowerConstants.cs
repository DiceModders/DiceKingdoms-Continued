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
			return 0f;
		}

		public float BuildingPower(BuildingTypeName buildingTypeName)
		{
			return 0f;
		}

		public float AttackPower(Island island)
		{
			return 0f;
		}

		public float DefensePower(Island island)
		{
			return 0f;
		}
	}
}
