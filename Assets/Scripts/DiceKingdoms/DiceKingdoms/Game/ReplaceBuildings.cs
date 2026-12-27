using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class ReplaceBuildings : Technology
	{
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private BuildingTypeName baseBuildingType;

		[SerializeField]
		private BuildingTypeName upgradedBuildingType;

		public BuildingType Base => buildingTypes.Get(baseBuildingType);

		public BuildingType Upgraded => buildingTypes.Get(upgradedBuildingType);

		// Icon of the upgraded building in the player's skin and colour.
		public override Sprite Icon(PlayerSkins skins, PlayerColor color)
		{
			return skins.GetBuildingVisualPrefab(buildingTypes.Get(upgradedBuildingType)).icons[color.Index];
		}

		// Every building of the base type (id order, snapshot) is removed with its remains and added again at the same
		// place as the upgraded type; health, turn built and disaster mark are kept (a damaged tower is not healed).
		public override void OnLearn(Island island)
		{
			IslandGrid grid = island.grid;
			BuildingType baseType = buildingTypes.Get(baseBuildingType);
			List<Building> matches = null;
			foreach (Building building in grid.Buildings)
			{
				if (building.type == baseType)
				{
					(matches ??= new List<Building>()).Add(building);
				}
			}
			if (matches == null)
			{
				return;
			}
			for (int i = 0; i < matches.Count; i++)
			{
				Building replacement = matches[i];
				replacement.type = buildingTypes.Get(upgradedBuildingType);
				Building.Id id = matches[i].id;
				grid.RemoveBuilding(id);
				grid.RemoveBuildingRemains(id);
				grid.AddBuilding(replacement);
			}
		}
	}
}
