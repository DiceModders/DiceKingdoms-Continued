using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Utility
{
	public static class FloatMath
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static float Sq(float x) => x * x;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static float3 XY0(this float2 a) => new float3(a.x, a.y, 0f);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static float3 X0Y(this float2 a) => new float3(a.x, 0f, a.y);
	}
}
