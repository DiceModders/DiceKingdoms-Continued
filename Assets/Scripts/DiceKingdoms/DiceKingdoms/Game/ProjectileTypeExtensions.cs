using System;
using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	public static class ProjectileTypeExtensions
	{
		// Flight ticks with d = integer sqrt of the squared distance: tower arrow d*20/100+5, archer arrow d*50/100+1,
		// fireball d*100/100+1.
		public static int Duration(this Projectile.Type type, int2 source, int2 target)
		{
			int factor;
			int offset;
			switch (type)
			{
				case Projectile.Type.ARROW_TOWER:
					factor = 20;
					offset = 5;
					break;
				case Projectile.Type.ARROW_ARCHER:
					factor = 50;
					offset = 1;
					break;
				case Projectile.Type.FIREBALL:
					factor = 100;
					offset = 1;
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(type), type, null);
			}
			return Projectile.Distance(source, target) * factor / 100 + offset;
		}

		// Damage a projectile deals to a building: tower arrow 0, archer arrow 1, fireball 8.
		public static int BuildingDamage(this Projectile.Type type)
		{
			switch (type)
			{
				case Projectile.Type.ARROW_TOWER: return 0;
				case Projectile.Type.ARROW_ARCHER: return 1;
				case Projectile.Type.FIREBALL: return 8;
				default: throw new ArgumentOutOfRangeException(nameof(type), type, null);
			}
		}

		// Visual landing height above the ground: arrows 0, fireball 0.2.
		public static float HeightEndOffset(this Projectile.Type type)
		{
			switch (type)
			{
				case Projectile.Type.ARROW_TOWER:
				case Projectile.Type.ARROW_ARCHER:
					return 0f;
				case Projectile.Type.FIREBALL:
					return 0.2f;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}
	}
}
