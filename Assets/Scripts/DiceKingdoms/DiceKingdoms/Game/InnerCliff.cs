using System;
using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	public struct InnerCliff : IEquatable<InnerCliff>
	{
		[Serializable]
		public struct Key : IEquatable<Key>
		{
			public int2 size;

			public Kind kind;

			public bool Equals(Key other)
			{
				return size.x == other.size.x && size.y == other.size.y && kind == other.kind;
			}

			public override bool Equals(object obj)
			{
				return obj is Key other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(size, kind);
			}

			public static bool operator ==(Key left, Key right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(Key left, Key right)
			{
				return !left.Equals(right);
			}

			public override string ToString()
			{
				return string.Format("{0}-{1}×{2}", kind, size.x, size.y);
			}
		}

		public enum Kind
		{
			MAIN = 0,
			EXTENSION = 1
		}

		public Key key;

		public GridTransform transform;

		// Tile box between Transform(0,0) and Transform(size - 1), both ends included.
		public readonly CombatGrid.UnsafeLayer<int>.PositionsEnumerable Positions()
		{
			int2 a = transform.Transform(int2.zero);
			int2 b = transform.Transform(key.size - 1);
			return new CombatGrid.UnsafeLayer<int>.PositionsEnumerable(math.min(a, b), math.max(a, b) + 1);
		}

		public bool Equals(InnerCliff other)
		{
			return key.Equals(other.key) && transform.Equals(other.transform);
		}

		public override bool Equals(object obj)
		{
			return obj is InnerCliff other && Equals(other);
		}

		public override int GetHashCode()
		{
			return HashCode.Combine(key, transform);
		}

		public static bool operator ==(InnerCliff left, InnerCliff right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(InnerCliff left, InnerCliff right)
		{
			return !left.Equals(right);
		}
	}
}
