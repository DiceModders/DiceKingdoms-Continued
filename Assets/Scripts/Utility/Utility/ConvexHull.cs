using Unity.Collections;
using Unity.Mathematics;

namespace Utility
{
	// Convex hull of 2D points (QuickHull, counter-clockwise from the rightmost point) and a margin point test.
	// Same operation order as the original: island sand depends on it.
	public static class ConvexHull
	{
		public static float2 RotateRight(float2 u)
		{
			return new float2(u.y, -u.x);
		}

		// First leftmost / rightmost points (by x); then the rightmost, the hull part right of rightmost -> leftmost,
		// the leftmost, the part right of leftmost -> rightmost.
		public static NativeList<float2> QuickHull(in NativeList<float2> points, Allocator allocator)
		{
			NativeList<float2> result = new NativeList<float2>(allocator);
			int left = -1;
			int right = -1;
			for (int i = 0; i < points.Length; i++)
			{
				if (left < 0 || points[i].x < points[left].x)
				{
					left = i;
				}
				if (right < 0 || points[right].x < points[i].x)
				{
					right = i;
				}
			}
			float2 a = points[left];
			float2 b = points[right];
			result.Add(b);
			FindHull(in points, b, a, ref result);
			result.Add(a);
			FindHull(in points, a, b, ref result);
			return result;
		}

		// Points strictly right of a -> b, the farthest first found as the next hull point, recursion on both sides.
		private static void FindHull(in NativeList<float2> subset, float2 a, float2 b, ref NativeList<float2> result)
		{
			NativeList<float2> outside = new NativeList<float2>(Allocator.Temp);
			float2 normal = RotateRight(b - a);
			float farthestDistance = 0f;
			float2 farthest = default;
			for (int i = 0; i < subset.Length; i++)
			{
				float2 point = subset[i];
				float distance = math.dot(normal, point - a);
				if (distance > 0f)
				{
					outside.Add(point);
					if (distance > farthestDistance)
					{
						farthestDistance = distance;
						farthest = point;
					}
				}
			}
			if (outside.Length > 0)
			{
				FindHull(in outside, a, farthest, ref result);
				result.Add(farthest);
				FindHull(in outside, farthest, b, ref result);
			}
			outside.Dispose();
		}

		// Inside when no edge (shorter edges than 1e-3 skipped) has the point more than margin on its outer side;
		// a negative margin shrinks the polygon.
		public static bool IsWithin(NativeList<float2> convexPolygon, float2 point, float margin = 0f)
		{
			for (int i = 0; i < convexPolygon.Length; i++)
			{
				float2 edge = convexPolygon[(i + 1) % convexPolygon.Length] - convexPolygon[i];
				if (math.lengthsq(edge) < 1E-06)
				{
					continue;
				}
				float2 normal = math.normalize(RotateRight(edge));
				if (math.dot(normal, point - convexPolygon[i]) > margin)
				{
					return false;
				}
			}
			return true;
		}
	}
}
