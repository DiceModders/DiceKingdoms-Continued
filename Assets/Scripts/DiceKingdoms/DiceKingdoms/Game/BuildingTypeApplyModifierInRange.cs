using System;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Building that gives a modifier to buildings of one type within range (Lighthouse: DOUBLE_FISH on Fishing Ships).
	// Lock-step: used by producer yields.
	[Serializable]
	public class BuildingTypeApplyModifierInRange : BuildingType
	{
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private int range;

		[SerializeField]
		private BuildingModifier modifier;

		[SerializeField]
		private BuildingTypeName affectedBuildingType;

		public int Range => range;

		public BuildingModifier Modifier => modifier;

		public BuildingType AffectedBuildingType => buildingTypes.Get(affectedBuildingType);

		// Target is of the affected type and one of its tiles is within range (squared distance) of the source's position.
		public bool Affects(Building source, Building target)
		{
			if ((object)target.type != AffectedBuildingType)
			{
				return false;
			}
			return AnyTileInRange(source.transform.position, target);
		}

		private bool AnyTileInRange(int2 sourcePosition, Building target)
		{
			int rangeSq = IntMath.Sq(range);
			int2[] local = target.type.localPositions;
			for (int i = 0; i < local.Length; i++)
			{
				if (IntMath.LengthSq(sourcePosition - target.transform.Transform(local[i])) <= rangeSq)
				{
					return true;
				}
			}
			return false;
		}

		// Any building of the island (active or not) that applies this modifier to the building. Same checks and order
		// as the original lambda (affected type, modifier, then the tiles); no allocation.
		public static bool HasModifier(Island island, BuildingModifier modifier, Building building)
		{
			foreach (Building source in island.grid.Buildings)
			{
				if (source.type is BuildingTypeApplyModifierInRange applier && (object)applier.AffectedBuildingType == building.type && applier.modifier == modifier && applier.AnyTileInRange(source.transform.position, building))
				{
					// Built-in Upkeep 1.0.3: no fish bonus from unpaid lighthouses (the mod's HasModifier postfix).
					return DiceKingdoms.Mods.UpkeepFeature.ModifierAllowed(island, building);
				}
			}
			return false;
		}
	}
}
