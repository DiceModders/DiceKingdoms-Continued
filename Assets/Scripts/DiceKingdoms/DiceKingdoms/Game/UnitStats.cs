using System;
using UnityEngine;
using Utility.Inspector;
using Utility.SoftFloat;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "UnitStats", menuName = "Dice-Kingdoms/UnitStats", order = 0)]
	public class UnitStats : ScriptableObject
	{
		[Serializable]
		public class Stats
		{
			public int attackPeriod;

			public int attackDelay;

			public int agroDistance;

			public Rational parryChance;

			public Rational blockArrowChance;

			public Opt<Ranged> rangedOpt;

			public Resource[] killRewardPool;

			public string lore;
		}

		[Serializable]
		public struct Rational
		{
			public int numerator;

			public int denominator;

			public static readonly Rational zero = new Rational { numerator = 0, denominator = 1 };

			public sfloat Value => (sfloat)numerator / (sfloat)denominator;
		}

		[Serializable]
		public struct Ranged
		{
			public int range;

			public Projectile.Type projectile;

			public Rational missChance;
		}

		public Stats archer;

		public Stats bourgeois;

		public Stats general;

		public Stats king;

		public Stats peasant;

		public Stats priest;

		public Stats soldier;

		public Stats sorcerer;

		public Stats templar;

		public Stats warlock;

		public Stats this[Unit.Type type]
		{
			get
			{
				switch (type)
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
					default: throw new ArgumentOutOfRangeException();
				}
			}
		}
	}
}
