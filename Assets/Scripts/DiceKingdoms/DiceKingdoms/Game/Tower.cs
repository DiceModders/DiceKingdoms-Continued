using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	// A shooting building (castle, guard tower) in the combat grid.
	public struct Tower
	{
		public readonly BuildingType.Tower specifications;

		public readonly int2 position;

		public int cooldown;

		public PseudoRandom miss;

		// The first shot waits NextInt(2 * period) ticks; one draw from the grid random.
		public Tower(BuildingType.Tower specifications, int2 position, ref Random random)
		{
			this.specifications = specifications;
			this.position = position;
			cooldown = random.NextInt(specifications.period * 2);
			miss = new PseudoRandom(CombatGrid.TOWER_MISS_CHANCE);
		}

		private Tower(Tower other, BuildingType.Tower specifications)
		{
			this.specifications = specifications;
			position = other.position;
			cooldown = other.cooldown;
			miss = other.miss;
		}

		// Built-in Upkeep: the same tower (cooldown already drawn) with another range; the mod wrote specifications.range in place.
		public Tower WithRange(int range)
		{
			BuildingType.Tower specs = specifications;
			specs.range = range;
			return new Tower(this, specs);
		}
	}
}
