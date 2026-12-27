using Unity.Mathematics;

namespace Utility.Spline
{
	// Cubic Hermite segment from start to end; t is clamped to [0, 1] (NaN -> 1).
	public readonly struct CubicHermite
	{
		public readonly struct Point
		{
			public readonly float3 position;

			public readonly float3 tangent;

			public Point(float3 position, float3 tangent)
			{
				this.position = position;
				this.tangent = tangent;
			}
		}

		// Central difference inside the segment, the end tangents at the ends.
		public readonly struct Derivative
		{
			public readonly CubicHermite spline;

			private const float DT = 0.001f;

			public float3 this[float t]
			{
				get
				{
					if (t <= DT)
					{
						return spline.start.tangent;
					}
					if (t < 1f - DT)
					{
						return (spline[t + DT] - spline[t - DT]) / (2f * DT);
					}
					return spline.end.tangent;
				}
			}

			public Derivative(CubicHermite spline)
			{
				this.spline = spline;
			}
		}

		private readonly Point start;

		private readonly Point end;

		public Derivative derivative => new Derivative(this);

		public float3 this[float t]
		{
			get
			{
				if (!(t <= 1f))
				{
					t = 1f;
				}
				if (!(t >= 0f))
				{
					t = 0f;
				}
				float t2 = t * t;
				float t3 = t * t2;
				float h00 = t3 + t3 - 3f * t2 + 1f;
				float h10 = t3 - (t2 + t2) + t;
				float h01 = -2f * t3 + 3f * t2;
				float h11 = t3 - t2;
				return start.position * h00 + start.tangent * h10 + end.position * h01 + end.tangent * h11;
			}
		}

		public CubicHermite(Point start, Point end)
		{
			this.start = start;
			this.end = end;
		}

		public static CubicHermite FromBezier(float3 start, float3 stepA, float3 stepB, float3 end)
		{
			return new CubicHermite(new Point(start, (stepA - start) * 3f), new Point(end, (end - stepB) * 3f));
		}

		public float Length(int samples = 256)
		{
			float length = 0f;
			for (int i = 0; i < samples; i++)
			{
				length += math.distance(this[(float)i / samples], this[(float)(i + 1) / samples]);
			}
			return length;
		}
	}
}
