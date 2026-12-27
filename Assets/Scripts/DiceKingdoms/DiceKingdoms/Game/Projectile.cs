using Unity.Mathematics;
using Utility;

namespace DiceKingdoms.Game
{
	public struct Projectile
	{
		public enum Type
		{
			ARROW_TOWER = 0,
			ARROW_ARCHER = 1,
			FIREBALL = 2
		}

		public Player owner;

		public int2 startPosition;

		public int2 endPosition;

		public int startTick;

		public int endTick;

		public Type type;

		// Integer Newton square root of the squared distance.
		public static int Distance(int2 a, int2 b)
		{
			int2 d = b - a;
			return IntMath.IntSqrt(d.x * d.x + d.y * d.y);
		}

		public static int DistanceSq(int2 a, int2 b)
		{
			int2 d = b - a;
			return d.x * d.x + d.y * d.y;
		}
	}
}
