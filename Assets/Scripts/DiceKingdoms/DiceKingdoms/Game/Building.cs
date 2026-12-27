using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using JetBrains.Annotations;
using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	public struct Building : IEquatable<Building>
	{
		// Rebuild: IEquatable added so dictionaries/sets keyed by Id do not box (same equality as the original).
		public readonly struct Id : IComparable<Id>, IEquatable<Id>
		{
			public readonly int value;

			public Id(int value)
			{
				this.value = value;
			}

			public bool Equals(Id other) => value == other.value;

			public override bool Equals(object obj) => obj is Id other && value == other.value;

			public override int GetHashCode() => value;

			/// <summary>Packs a grid position: y in the high 16 bits, x in the low bits.</summary>
			public static Id OfPosition(int2 position) => new Id(position.y << 16 | position.x);

			public static bool operator ==(Id lhs, Id rhs) => lhs.value == rhs.value;

			public static bool operator !=(Id lhs, Id rhs) => lhs.value != rhs.value;

			public override string ToString() => value.ToString();

			public int CompareTo(Id other) => value.CompareTo(other.value);
		}

		public BuildingType type;

		public GridTransform transform;

		[CanBeNull]
		public Disaster affectedByDisaster;

		public int health;

		public int turnBuilt;

		// A building hit by a disaster stays inactive until it is repaired.
		public bool Active => affectedByDisaster == null;

		// Anchor position packed as (y << 16) | x: two buildings with the same anchor share an id.
		public Id id => Id.OfPosition(transform.position);

		// Footprint tiles in localPositions order. Hot paths in IslandGrid read localPositions directly.
		public IEnumerable<int2> Positions()
		{
			int2[] local = type.localPositions;
			GridTransform t = transform;
			for (int i = 0; i < local.Length; i++)
			{
				yield return t.Transform(local[i]);
			}
		}

		public bool IsWaterPosition(int2 position)
		{
			int2[] water = type.localPositionsInWater;
			for (int i = 0; i < water.Length; i++)
			{
				int2 p = transform.Transform(water[i]);
				if (p.x == position.x && p.y == position.y)
				{
					return true;
				}
			}
			return false;
		}

		public bool Equals(Building other)
		{
			return (object)type == other.type && transform.Equals(other.transform) && (object)affectedByDisaster == other.affectedByDisaster
				&& health == other.health && turnBuilt == other.turnBuilt;
		}

		public override bool Equals(object obj)
		{
			return obj is Building other && Equals(other);
		}

		public override int GetHashCode()
		{
			return HashCode.Combine(type, transform, affectedByDisaster, health, turnBuilt);
		}

		public static bool operator ==(Building left, Building right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(Building left, Building right)
		{
			return !left.Equals(right);
		}

		// Full health, no disaster, built this turn.
		public void SetNewlyBuilt(int turn)
		{
			health = type.health;
			affectedByDisaster = null;
			turnBuilt = turn;
		}

		public static string TypeDebugName(Building? buildingOpt)
		{
			return buildingOpt.HasValue ? buildingOpt.GetValueOrDefault().type.ToString() : "<null>";
		}

		public override string ToString()
		{
			return string.Format("[{0} at {1}]", TypeDebugName(this), transform.position);
		}
	}
}
