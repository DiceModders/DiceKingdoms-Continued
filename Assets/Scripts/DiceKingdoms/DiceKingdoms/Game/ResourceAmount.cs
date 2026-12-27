using System;

namespace DiceKingdoms.Game
{
	/// <summary>
	/// Amount per resource. Field order is the wire order (8 x Int32Packed). Arithmetic wraps on overflow
	/// (unchecked, as in the original); comparisons are per resource (all must hold).
	/// </summary>
	[Serializable]
	public struct ResourceAmount : IEquatable<ResourceAmount>
	{
		public static readonly ResourceAmount ZERO;

		public int food;

		public int wood;

		public int stone;

		public int gold;

		public int hammer;

		public int culture;

		public int military;

		public int disaster;

		public int this[Resource resource]
		{
			get
			{
				switch (resource)
				{
					case Resource.FOOD: return food;
					case Resource.WOOD: return wood;
					case Resource.STONE: return stone;
					case Resource.GOLD: return gold;
					case Resource.HAMMER: return hammer;
					case Resource.CULTURE: return culture;
					case Resource.MILITARY: return military;
					case Resource.DISASTER: return disaster;
					default: throw new ArgumentOutOfRangeException(nameof(resource), resource, null);
				}
			}
			set
			{
				switch (resource)
				{
					case Resource.FOOD: food = value; return;
					case Resource.WOOD: wood = value; return;
					case Resource.STONE: stone = value; return;
					case Resource.GOLD: gold = value; return;
					case Resource.HAMMER: hammer = value; return;
					case Resource.CULTURE: culture = value; return;
					case Resource.MILITARY: military = value; return;
					case Resource.DISASTER: disaster = value; return;
					default: throw new ArgumentOutOfRangeException(nameof(resource), resource, null);
				}
			}
		}

		public int Total => unchecked(food + wood + stone + gold + hammer + culture + military + disaster);

		public bool Equals(ResourceAmount other)
		{
			return food == other.food && wood == other.wood && stone == other.stone && gold == other.gold
				&& hammer == other.hammer && culture == other.culture && military == other.military
				&& disaster == other.disaster;
		}

		public override bool Equals(object obj)
		{
			return obj is ResourceAmount other && Equals(other);
		}

		public override int GetHashCode()
		{
			unchecked
			{
				return ((((((food * 397 ^ wood) * 397 ^ stone) * 397 ^ gold) * 397 ^ hammer) * 397 ^ culture) * 397
					^ military) * 397 ^ disaster;
			}
		}

		public static ResourceAmount operator +(ResourceAmount a)
		{
			return a;
		}

		public static ResourceAmount operator -(ResourceAmount a)
		{
			unchecked
			{
				return new ResourceAmount
				{
					food = -a.food,
					wood = -a.wood,
					stone = -a.stone,
					gold = -a.gold,
					hammer = -a.hammer,
					culture = -a.culture,
					military = -a.military,
					disaster = -a.disaster
				};
			}
		}

		public static ResourceAmount operator +(ResourceAmount a, ResourceAmount b)
		{
			unchecked
			{
				return new ResourceAmount
				{
					food = a.food + b.food,
					wood = a.wood + b.wood,
					stone = a.stone + b.stone,
					gold = a.gold + b.gold,
					hammer = a.hammer + b.hammer,
					culture = a.culture + b.culture,
					military = a.military + b.military,
					disaster = a.disaster + b.disaster
				};
			}
		}

		public static bool operator >=(ResourceAmount a, ResourceAmount b)
		{
			return a.food >= b.food && a.wood >= b.wood && a.stone >= b.stone && a.gold >= b.gold
				&& a.hammer >= b.hammer && a.culture >= b.culture && a.military >= b.military
				&& a.disaster >= b.disaster;
		}

		public static bool operator <=(ResourceAmount a, ResourceAmount b)
		{
			return a.food <= b.food && a.wood <= b.wood && a.stone <= b.stone && a.gold <= b.gold
				&& a.hammer <= b.hammer && a.culture <= b.culture && a.military <= b.military
				&& a.disaster <= b.disaster;
		}

		public static ResourceAmount operator -(ResourceAmount a, ResourceAmount b)
		{
			unchecked
			{
				return new ResourceAmount
				{
					food = a.food - b.food,
					wood = a.wood - b.wood,
					stone = a.stone - b.stone,
					gold = a.gold - b.gold,
					hammer = a.hammer - b.hammer,
					culture = a.culture - b.culture,
					military = a.military - b.military,
					disaster = a.disaster - b.disaster
				};
			}
		}

		public static ResourceAmount operator *(int a, ResourceAmount b)
		{
			unchecked
			{
				return new ResourceAmount
				{
					food = a * b.food,
					wood = a * b.wood,
					stone = a * b.stone,
					gold = a * b.gold,
					hammer = a * b.hammer,
					culture = a * b.culture,
					military = a * b.military,
					disaster = a * b.disaster
				};
			}
		}

		public static bool operator ==(ResourceAmount a, ResourceAmount b)
		{
			return a.Equals(b);
		}

		public static bool operator !=(ResourceAmount a, ResourceAmount b)
		{
			return !a.Equals(b);
		}

		public static ResourceAmount Max(ResourceAmount a, ResourceAmount b)
		{
			return new ResourceAmount
			{
				food = Math.Max(a.food, b.food),
				wood = Math.Max(a.wood, b.wood),
				stone = Math.Max(a.stone, b.stone),
				gold = Math.Max(a.gold, b.gold),
				hammer = Math.Max(a.hammer, b.hammer),
				culture = Math.Max(a.culture, b.culture),
				military = Math.Max(a.military, b.military),
				disaster = Math.Max(a.disaster, b.disaster)
			};
		}

		public static ResourceAmount Min(ResourceAmount a, ResourceAmount b)
		{
			return new ResourceAmount
			{
				food = Math.Min(a.food, b.food),
				wood = Math.Min(a.wood, b.wood),
				stone = Math.Min(a.stone, b.stone),
				gold = Math.Min(a.gold, b.gold),
				hammer = Math.Min(a.hammer, b.hammer),
				culture = Math.Min(a.culture, b.culture),
				military = Math.Min(a.military, b.military),
				disaster = Math.Min(a.disaster, b.disaster)
			};
		}

		// "(food wood stone gold hammer culture military disaster)", current culture (original string.Format).
		public override string ToString()
		{
			return string.Format("({0} {1} {2} {3} {4} {5} {6} {7})", food, wood, stone, gold, hammer, culture, military, disaster);
		}
	}
}
