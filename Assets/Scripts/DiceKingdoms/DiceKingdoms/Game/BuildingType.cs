using System;
using Unity.Mathematics;
using Utility.Inspector;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class BuildingType : IEquatable<BuildingType>
	{
		[Serializable]
		public struct Tower
		{
			public int range;

			public int period;

			public int2 combatGridOffset;

			public float visualHeight;

			// The original returns an unchanged copy (no per-island modifiers).
			public Tower ForIsland(Island island)
			{
				return this;
			}
		}

		[Serializable]
		public struct HeightOverride
		{
			public int2 position;

			public float height;
		}

		public BuildingTypeName name;

		public int2[] localPositions;

		public int2[] localPositionsInWater;

		public HeightOverride[] heightOverrides;

		public BuildingVisual visualPrefab;

		public ResourceAmount storageCapacity;

		public ResourceAmount cost;

		public int tier;

		public int bulkSize;

		public int health;

		public bool fortification;

		public bool garrison;

		public ResourceAmount pillageReward;

		public ResourceAmount remainsReward;

		public Opt<Tower> tower;

		public bool hasEffectDescription;

		// "WOOD_CUTTER" -> "Wood Cutter" (invariant culture).
		public string DisplayName => System.Globalization.CultureInfo.InvariantCulture.TextInfo
			.ToTitleCase(name.ToString().ToLowerInvariant().Replace('_', ' '));

		// Types without a cost (Castle) are never placed in the build phase.
		public bool IsBuildable => cost != ResourceAmount.ZERO;

		public bool HasEffectDescription => hasEffectDescription;

		public bool IsWaterPosition(int2 localPosition)
		{
			int2[] water = localPositionsInWater;
			for (int i = 0; i < water.Length; i++)
			{
				if (water[i].x == localPosition.x && water[i].y == localPosition.y)
				{
					return true;
				}
			}
			return false;
		}

		// First override at this local tile; no overrides array throws like the original.
		public float? GetHeightOverride(int2 localPosition)
		{
			HeightOverride[] overrides = heightOverrides;
			for (int i = 0; i < overrides.Length; i++)
			{
				if (overrides[i].position.x == localPosition.x && overrides[i].position.y == localPosition.y)
				{
					return overrides[i].height;
				}
			}
			return null;
		}

		// "WOOD_CUTTER" -> "wood-cutter" (text tokens {b.name}, sprite names).
		public override string ToString()
		{
			return name.ToString().ToLowerInvariant().Replace('_', '-');
		}

		// Reference equality (original); keys the BuildingSerialization index table.
		public bool Equals(BuildingType other)
		{
			return (object)this == other;
		}
	}
}
