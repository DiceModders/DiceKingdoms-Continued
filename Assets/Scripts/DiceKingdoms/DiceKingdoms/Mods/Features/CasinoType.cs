using DiceKingdoms.Game;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Casino as building type 24 (Casino 1.0.2 CasinoType.cs): appended to BuildingTypes.Types / typesByName on every computer, ALWAYS (rule on
	/// or off), so BuildingSerialization sends a Casino as index 24 exactly like an original player with the mod. Shape and visual prefab from the
	/// Market; cost wood 3 stone 2 gold 2 hammer 1, tier 2, health 20, pillage gold 3, remains wood 1 stone 1, no storage, no tower; effect text on
	/// (texts <c>building.24.*</c> via <c>gamekey:</c>). Pure data: no feature switch is read here.
	/// </summary>
	public static class CasinoType
	{
		public const BuildingTypeName Name = (BuildingTypeName)24;

		public static BuildingType Type { get; private set; }

		public static BuildingType Market { get; private set; }

		/// <summary>BuildingTypes.Init: the list with the Casino at its end (made once from the Market).</summary>
		public static BuildingType[] Append(BuildingType[] list, BuildingType market)
		{
			if (list == null || list.Length == 0 || market == null) return list;
			for (int i = 0; i < list.Length; i++)
				if (list[i] != null && list[i].name == Name) return list;
			Market = market;
			if (Type == null)
			{
				Type = new BuildingType
				{
					name = Name,
					localPositions = market.localPositions,
					localPositionsInWater = market.localPositionsInWater,
					heightOverrides = market.heightOverrides,
					visualPrefab = market.visualPrefab,
					storageCapacity = default,
					cost = new ResourceAmount { wood = 3, stone = 2, gold = 2, hammer = 1 },
					tier = 2,
					bulkSize = market.bulkSize,
					health = 20,
					fortification = false,
					garrison = false,
					pillageReward = new ResourceAmount { gold = 3 },
					remainsReward = new ResourceAmount { wood = 1, stone = 1 },
					hasEffectDescription = true,
				};
			}
			BuildingType[] bigger = new BuildingType[list.Length + 1];
			for (int i = 0; i < list.Length; i++) bigger[i] = list[i];
			bigger[list.Length] = Type;
			return bigger;
		}

		public static bool Is(BuildingType type) => type != null && type.name == Name;

		/// <summary>The island's first Casino (building id value), or -1.</summary>
		public static int Find(IslandGrid grid)
		{
			if (grid == null) return -1;
			foreach (Building b in grid.Buildings)
				if (b.type != null && b.type.name == Name) return b.id.value;
			return -1;
		}

		public static bool IsCasino(IslandGrid grid, int id)
		{
			if (grid == null || id < 0) return false;
			foreach (Building b in grid.Buildings)
				if (b.type != null && b.type.name == Name && b.id.value == id) return true;
			return false;
		}

		public static bool HasUniversity(IslandGrid grid)
		{
			if (grid == null) return false;
			foreach (Building b in grid.Buildings)
				if (b.type != null && b.type.name == BuildingTypeName.UNIVERSITY) return true;
			return false;
		}
	}
}
