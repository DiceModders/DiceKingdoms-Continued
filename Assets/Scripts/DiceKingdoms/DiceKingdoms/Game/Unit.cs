using System;
using JetBrains.Annotations;
using Unity.Mathematics;
using Utility.SoftFloat;

namespace DiceKingdoms.Game
{
	// A combat figure. No hit points: a hit that is not parried or blocked kills.
	public struct Unit
	{
		// Index into CombatGrid.units / unitExists (ids are never reused within one fight).
		public readonly struct Id : IEquatable<Id>
		{
			public readonly int value;

			public static readonly Id FIRST = new Id(0);

			public Id Next => new Id(value + 1);

			public Id(int value)
			{
				this.value = value;
			}

			public bool Equals(Id other)
			{
				return value == other.value;
			}

			public override bool Equals(object obj)
			{
				return obj is Id other && value == other.value;
			}

			public override int GetHashCode()
			{
				return value;
			}

			public static bool operator ==(Id left, Id right)
			{
				return left.value == right.value;
			}

			public static bool operator !=(Id left, Id right)
			{
				return left.value != right.value;
			}

			public static implicit operator int(Id value)
			{
				return value.value;
			}

			public override string ToString()
			{
				return value.ToString();
			}
		}

		public enum Type
		{
			ARCHER = 0,
			BOURGEOIS = 1,
			GENERAL = 2,
			KING = 3,
			PEASANT = 4,
			PRIEST = 5,
			SOLDIER = 6,
			SORCERER = 7,
			TEMPLAR = 8,
			WARLOCK = 9
		}

		public enum Family
		{
			INHABITANT = 0,
			SOLDIER_MELEE = 1,
			SOLDIER_RANGED = 2
		}

		public enum State
		{
			IDLE = 0,
			MOVE = 1,
			ATTACK = 2
		}

		public readonly Player owner;

		public readonly Type type;

		[CanBeNull]
		public readonly Deployment deployment;

		public readonly UnitStats.Stats stats;

		public int2 position;

		public State state;

		public int2 statePosition;

		public Id? stateUnitTarget;

		public int stateEnterTick;

		public int stateExitTick;

		public PseudoRandom parry;

		public PseudoRandom block;

		public PseudoRandom rangedMiss;

		// Chances are sfloat(numerator) / sfloat(denominator) (0/0 gives NaN, which never succeeds); a melee unit's
		// ranged miss is zero.
		public Unit(Type type, Player owner, Deployment deployment, int2 position, UnitStats.Stats stats)
		{
			this.owner = owner;
			this.type = type;
			this.deployment = deployment;
			this.stats = stats;
			this.position = position;
			state = State.IDLE;
			statePosition = default;
			stateUnitTarget = null;
			stateEnterTick = 0;
			stateExitTick = 0;
			parry = default;
			block = default;
			rangedMiss = default;
			if (stats == null)
			{
				return;
			}
			parry = new PseudoRandom((sfloat)stats.parryChance.numerator / (sfloat)stats.parryChance.denominator);
			block = new PseudoRandom((sfloat)stats.blockArrowChance.numerator / (sfloat)stats.blockArrowChance.denominator);
			rangedMiss = new PseudoRandom(stats.rangedOpt.hasValue ? stats.rangedOpt.value.missChance.Value : sfloat.Zero);
		}
	}
}
