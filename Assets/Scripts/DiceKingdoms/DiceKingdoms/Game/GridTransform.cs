using System;
using System.Runtime.CompilerServices;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Tile transform of buildings and inner cliffs: anchor position, quarter-turn orientation, optional X mirror.
	// All integer math (lock-step): footprints, neighbours and placement depend on it.
	public struct GridTransform
	{
		public readonly struct Mirroring
		{
			public enum Value
			{
				STANDARD = 0,
				MIRRORED = 1
			}

			public readonly Value value;

			public static readonly Mirroring STANDARD = new Mirroring(Value.STANDARD);

			public static readonly Mirroring MIRRORED = new Mirroring(Value.MIRRORED);

			// Index = wire value (GridTransformSerialization).
			public static readonly Mirroring[] VALUES = { STANDARD, MIRRORED };

			public int ScaleX
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get
				{
					switch (value)
					{
						case Value.STANDARD: return 1;
						case Value.MIRRORED: return -1;
						default: throw new ArgumentOutOfRangeException(nameof(value), value, null);
					}
				}
			}

			public Mirroring Opposite => new Mirroring((Value)(((int)value + 1) % 2));

			private Mirroring(Value value)
			{
				this.value = value;
			}

			public bool Equals(Mirroring other) => value == other.value;

			public override bool Equals(object obj) => obj is Mirroring other && value == other.value;

			public override int GetHashCode() => (int)value;

			public static bool operator ==(Mirroring left, Mirroring right) => left.value == right.value;

			public static bool operator !=(Mirroring left, Mirroring right) => left.value != right.value;
		}

		public readonly struct Orientation
		{
			public enum Value
			{
				EAST = 0,
				NORTH = 1,
				WEST = 2,
				SOUTH = 3
			}

			public readonly Value value;

			public static readonly Orientation EAST = new Orientation(Value.EAST);

			public static readonly Orientation NORTH = new Orientation(Value.NORTH);

			public static readonly Orientation WEST = new Orientation(Value.WEST);

			public static readonly Orientation SOUTH = new Orientation(Value.SOUTH);

			// Index = wire value (GridTransformSerialization). Also the iteration order of neighbour and placement scans.
			public static readonly Orientation[] VALUES = { EAST, NORTH, WEST, SOUTH };

			public float Angle => (int)value * 90;

			public int2 Direction => new int2(Cos, Sin);

			public Orientation Increment => new Orientation((Value)(((int)value + 1) % 4));

			public Orientation Decrement => new Orientation((Value)(((int)value + 3) % 4));

			public Orientation Opposite => new Orientation((Value)(((int)value + 2) % 4));

			public int Cos
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get
				{
					switch (value)
					{
						case Value.EAST: return 1;
						case Value.NORTH: return 0;
						case Value.WEST: return -1;
						case Value.SOUTH: return 0;
						default: throw new ArgumentOutOfRangeException(nameof(value), value, null);
					}
				}
			}

			public int Sin
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get
				{
					switch (value)
					{
						case Value.EAST: return 0;
						case Value.NORTH: return 1;
						case Value.WEST: return 0;
						case Value.SOUTH: return -1;
						default: throw new ArgumentOutOfRangeException(nameof(value), value, null);
					}
				}
			}

			public Orientation(Value value)
			{
				this.value = value;
			}

			// x > 0 east, else y > 0 north, else x < 0 west, else y < 0 south; zero throws.
			public static Orientation FromDelta(int2 delta)
			{
				if (delta.x > 0)
				{
					return EAST;
				}
				if (delta.y > 0)
				{
					return NORTH;
				}
				if (delta.x < 0)
				{
					return WEST;
				}
				if (delta.y < 0)
				{
					return SOUTH;
				}
				throw new ArgumentOutOfRangeException(nameof(delta));
			}

			public bool Equals(Orientation other) => value == other.value;

			public override bool Equals(object obj) => obj is Orientation other && value == other.value;

			public override int GetHashCode() => (int)value;

			public static bool operator ==(Orientation left, Orientation right) => left.value == right.value;

			public static bool operator !=(Orientation left, Orientation right) => left.value != right.value;

			public override string ToString() => value.ToString();
		}

		private struct Pair<T>
		{
			public T local;

			public T transformed;
		}

		public int2 position;

		public Orientation orientation;

		public Mirroring mirroring;

		public static readonly GridTransform IDENTITY = new GridTransform(int2.zero, Orientation.EAST);

		// ((v.x cos - v.y sin) * scaleX, v.x sin + v.y cos)
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public readonly int2 TransformVector(int2 vector)
		{
			int cos = orientation.Cos;
			int sin = orientation.Sin;
			int scaleX = mirroring.ScaleX;
			return new int2((vector.x * cos - vector.y * sin) * scaleX, vector.x * sin + vector.y * cos);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public readonly int2 Transform(int2 point)
		{
			return position + TransformVector(point);
		}

		// Composition: the child's direction is turned by this transform; a mirrored parent flips the child's mirroring.
		public readonly GridTransform Transform(GridTransform transform)
		{
			GridTransform result = default;
			result.position = Transform(transform.position);
			result.orientation = Orientation.FromDelta(TransformVector(transform.orientation.Direction));
			switch (mirroring.value)
			{
				case Mirroring.Value.STANDARD:
					result.mirroring = transform.mirroring;
					break;
				case Mirroring.Value.MIRRORED:
					result.mirroring = transform.mirroring.Opposite;
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			return result;
		}

		// Combat grid has two cells per tile: 2 * position plus a per-orientation/mirroring corner offset.
		public readonly int2 TransformCombat(int2 point)
		{
			int2 offset;
			switch (orientation.value)
			{
				case Orientation.Value.EAST: offset = new int2(0, 0); break;
				case Orientation.Value.NORTH: offset = new int2(1, 0); break;
				case Orientation.Value.WEST: offset = new int2(1, 1); break;
				case Orientation.Value.SOUTH: offset = new int2(0, 1); break;
				default: throw new ArgumentOutOfRangeException();
			}
			switch (mirroring.value)
			{
				case Mirroring.Value.STANDARD: break;
				case Mirroring.Value.MIRRORED: offset.x += 1; break;
				default: throw new ArgumentOutOfRangeException();
			}
			return TransformVector(point) + position * 2 + offset;
		}

		// ((v.x cos + v.y sin) * scaleX, v.y cos - v.x sin)
		public readonly int2 InverseTransformVector(int2 vector)
		{
			int cos = orientation.Cos;
			int sin = orientation.Sin;
			int scaleX = mirroring.ScaleX;
			return new int2((vector.y * sin + vector.x * cos) * scaleX, vector.y * cos - vector.x * sin);
		}

		public readonly int2 InverseTransform(int2 point)
		{
			return InverseTransformVector(point - Transform(int2.zero));
		}

		public readonly int2 InverseTransformCombat(int2 point)
		{
			return InverseTransformVector(point - TransformCombat(int2.zero));
		}

		// Places a model: pivot at the centre of tile (0,0), quarter turns about down * scaleX, X scale = scaleX.
		public readonly void Apply(Transform transform, Transform parent)
		{
			transform.position = parent.TransformPoint(new Vector3(position.x + 0.5f, 0f, position.y + 0.5f));
			int scaleX = mirroring.ScaleX;
			transform.rotation = parent.rotation * Quaternion.AngleAxis((int)orientation.value * 90, Vector3.down * scaleX);
			transform.localScale = new Vector3(mirroring.ScaleX, 1f, 1f);
		}

		public readonly bool Equals(GridTransform other)
		{
			return position.x == other.position.x && position.y == other.position.y && orientation.value == other.orientation.value && mirroring.value == other.mirroring.value;
		}

		public override readonly bool Equals(object obj)
		{
			return obj is GridTransform other && Equals(other);
		}

		public override readonly int GetHashCode()
		{
			return ((position.GetHashCode() * 397) ^ (int)orientation.value) * 397 ^ (int)mirroring.value;
		}

		public static bool operator ==(GridTransform left, GridTransform right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(GridTransform left, GridTransform right)
		{
			return !left.Equals(right);
		}

		public GridTransform(int2 position, Orientation orientation)
		{
			this.position = position;
			this.orientation = orientation;
			mirroring = Mirroring.STANDARD;
		}

		// The transform that maps every local combat cell onto its transformed cell (used to find a landed ship's
		// placement from its walkable cells). Visual only: every orientation and mirroring is tried, the position
		// follows from the first pair; the first transform matching every pair wins (identity when none does).
		public static GridTransform SolveCombat(int2[] local, int2[] transformed)
		{
			if (local.Length == 0 || transformed.Length < local.Length)
			{
				return IDENTITY;
			}
			Mirroring[] mirrorings = Mirroring.VALUES;
			Orientation[] orientations = Orientation.VALUES;
			for (int m = 0; m < mirrorings.Length; m++)
			{
				for (int o = 0; o < orientations.Length; o++)
				{
					GridTransform candidate = new GridTransform(int2.zero, orientations[o]) { mirroring = mirrorings[m] };
					int2 delta = transformed[0] - candidate.TransformCombat(local[0]);
					if ((delta.x & 1) != 0 || (delta.y & 1) != 0)
					{
						continue;
					}
					candidate.position = delta / 2;
					bool match = true;
					for (int i = 1; i < local.Length && match; i++)
					{
						match = candidate.TransformCombat(local[i]).Equals(transformed[i]);
					}
					if (match)
					{
						return candidate;
					}
				}
			}
			return IDENTITY;
		}
	}
}
