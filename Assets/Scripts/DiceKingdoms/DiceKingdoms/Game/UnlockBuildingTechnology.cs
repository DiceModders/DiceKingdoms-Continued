using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class UnlockBuildingTechnology : Technology
	{
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private BuildingTypeName buildingTypeName;

		public BuildingType BuildingType => buildingTypes.Get(buildingTypeName);

		// Icon of the unlocked building in the player's skin and colour.
		public override Sprite Icon(PlayerSkins skins, PlayerColor color)
		{
			return skins.GetBuildingVisualPrefab(buildingTypes.Get(buildingTypeName)).Icon(color);
		}

		public override void OnLearn(Island island)
		{
		}
	}
}
