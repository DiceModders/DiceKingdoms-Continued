using Unity.Mathematics;

namespace Utility
{
	/// <summary>Ellipse with axes Right / Up (not required to be unit vectors) and per-axis radii.</summary>
	public readonly struct Ellipse
	{
		public float2 Center { get; }

		public float2 Right { get; }

		public float2 Up { get; }

		public float2 Radius { get; }

		public Ellipse(float2 center, float2 right, float2 up, float2 radius)
		{
			Center = center;
			Right = right;
			Up = up;
			Radius = radius;
		}

		public bool Contains(float2 p)
		{
			float2 d = p - Center;
			float u = (Right.y * d.y + Right.x * d.x) / Radius.x;
			float v = (Up.y * d.y + Up.x * d.x) / Radius.y;
			return v * v + u * u <= 1f;
		}

		// Rejection sampling, two draws per try (x then y) in the bounding box of the radii; same draw order and
		// arithmetic as the original (SpawnIslands is seeded from the match random).
		// The original returns Right*x + Up*y without Center; the only caller uses Center = 0, so adding it changes nothing.
		public float2 Sample(ref Random random)
		{
			while (true)
			{
				float x = random.NextFloat(-Radius.x, Radius.x);
				float y = random.NextFloat(-Radius.y, Radius.y);
				float2 p = new float2(Right.x * x + Up.x * y, Right.y * x + Up.y * y) + Center;
				if (Contains(p))
				{
					return p;
				}
			}
		}
	}
}
