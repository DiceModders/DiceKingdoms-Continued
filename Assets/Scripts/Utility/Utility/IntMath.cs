using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Utility
{
	// Integer helpers. Every result is wrapping int arithmetic, as in the original.
	public static class IntMath
	{
		// Newton iteration from x / 2; returns x itself for 0 and 1 (and for negative x whose half is 0).
		public static int IntSqrt(int x)
		{
			int next = x >> 1;
			if (next == 0)
			{
				return x;
			}
			int current;
			do
			{
				current = next;
				next = (current + x / current) >> 1;
			}
			while (next < current);
			return current;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int Sq(int x) => x * x;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int2 Sq(int2 x) => x * x;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int LengthSq(int2 a) => a.x * a.x + a.y * a.y;

		public static int3 Cross(int3 x, int3 y)
		{
			return new int3(x.y * y.z - y.y * x.z, y.x * x.z - y.z * x.x, y.y * x.x - y.x * x.y);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int3 XY0(this int2 a) => new int3(a.x, a.y, 0);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int3 X0Y(this int2 a) => new int3(a.x, 0, a.y);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int Sign(int x) => x > 0 ? 1 : (x < 0 ? -1 : 0);

		// Repeated multiplication, p <= 0 gives 1.
		public static int Pow(int x, int p)
		{
			int result = 1;
			for (int i = 0; i < p; i++)
			{
				result *= x;
			}
			return result;
		}

		// Size of part splitIndex when parts are split into splits nearly equal pieces (the first remainder pieces get one more).
		public static int SplitParts(int parts, int splits, int splitIndex)
		{
			int quotient = System.Math.DivRem(parts, splits, out int remainder);
			return quotient + (splitIndex < remainder ? 1 : 0);
		}
	}
}
