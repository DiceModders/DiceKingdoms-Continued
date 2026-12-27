using System;

namespace DiceKingdoms.Game
{
	public static class UnitTypeExtensions
	{
		// ARCHER, SOLDIER, TEMPLAR, WARLOCK (SORCERER is an inhabitant).
		public static bool IsSoldier(this Unit.Type type)
		{
			switch (type)
			{
				case Unit.Type.ARCHER:
				case Unit.Type.SOLDIER:
				case Unit.Type.TEMPLAR:
				case Unit.Type.WARLOCK:
					return true;
				default:
					return false;
			}
		}

		public static Unit.Family Family(this Unit.Type type)
		{
			switch (type)
			{
				case Unit.Type.ARCHER: return Unit.Family.SOLDIER_RANGED;
				case Unit.Type.SOLDIER: return Unit.Family.SOLDIER_MELEE;
				case Unit.Type.TEMPLAR: return Unit.Family.SOLDIER_MELEE;
				case Unit.Type.WARLOCK: return Unit.Family.SOLDIER_RANGED;
				default: return Unit.Family.INHABITANT;
			}
		}

		public static bool IsSoldier(this Unit.Family family)
		{
			switch (family)
			{
				case Unit.Family.INHABITANT: return false;
				case Unit.Family.SOLDIER_MELEE:
				case Unit.Family.SOLDIER_RANGED:
					return true;
				default: throw new ArgumentOutOfRangeException(nameof(family), family, null);
			}
		}

		public static Unit.Type BaseSoldier(this Unit.Family family)
		{
			switch (family)
			{
				case Unit.Family.SOLDIER_MELEE: return Unit.Type.SOLDIER;
				case Unit.Family.SOLDIER_RANGED: return Unit.Type.ARCHER;
				default: throw new ArgumentOutOfRangeException(nameof(family), family, null);
			}
		}
	}
}
