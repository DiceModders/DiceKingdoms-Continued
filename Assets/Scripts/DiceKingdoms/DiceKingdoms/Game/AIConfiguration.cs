using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "AIConfiguration", menuName = "Dice-Kingdoms/AIConfiguration", order = 0)]
	public class AIConfiguration : ScriptableObject
	{
		[Serializable]
		public struct DifficultyLevelConfiguration
		{
			public float limitBuildingScore;

			public float aggressiveness;

			public float defensiveness;

			public ResourceFactors harvestMultiplier;

			public int maxLavaToClean;
		}

		[Serializable]
		public struct ResourceFactors
		{
			public float food;

			public float wood;

			public float stone;

			public float gold;

			public float hammer;

			public float culture;

			public float military;

			public float disaster;

			public float this[Resource resource]
			{
				get
				{
					switch (resource)
					{
						case Resource.FOOD:
							return food;
						case Resource.WOOD:
							return wood;
						case Resource.STONE:
							return stone;
						case Resource.GOLD:
							return gold;
						case Resource.HAMMER:
							return hammer;
						case Resource.CULTURE:
							return culture;
						case Resource.MILITARY:
							return military;
						case Resource.DISASTER:
							return disaster;
						default:
							throw new ArgumentOutOfRangeException(nameof(resource), resource, null);
					}
				}
			}
		}

		[Header("General")]
		public int hammerToKeep;

		public int shipPerBuilding;

		public int sorcererTowerLimit;

		public int turnCountLimit;

		public int topBuildingCountToPlace;

		public float attackScoreRandomness;

		[Header("Difficulty")]
		public DifficultyLevelConfiguration passive;

		public DifficultyLevelConfiguration peasant;

		public DifficultyLevelConfiguration bourgeois;

		public DifficultyLevelConfiguration general;

		public DifficultyLevelConfiguration king;

		public DifficultyLevelConfiguration sorcerer;

		[Header("Attack Score")]
		public int turnCountBerserk;

		public float soldierFactor;

		public float archerFactor;

		public float templarFactor;

		public float sorcererFactor;

		[Range(0f, 1f)]
		public float requireShipFactor;

		public float guardTowerFactor;

		public float towerUpgradeFactor;

		public float wallFactor;

		public float inhabitantFactor;

		public float builtResourcesFactor;

		public float storedResourcesFactor;

		public float castleFactor;

		public DifficultyLevelConfiguration Difficulty(Player.AIState.DifficultyLevel level)
		{
			switch (level)
			{
				case Player.AIState.DifficultyLevel.PASSIVE:
					return passive;
				case Player.AIState.DifficultyLevel.PEASANT:
					return peasant;
				case Player.AIState.DifficultyLevel.BOURGEOIS:
					return bourgeois;
				case Player.AIState.DifficultyLevel.GENERAL:
					return general;
				case Player.AIState.DifficultyLevel.KING:
					return king;
				case Player.AIState.DifficultyLevel.SORCERER:
					return sorcerer;
				default:
					throw new ArgumentOutOfRangeException(nameof(level), level, null);
			}
		}
	}
}
