using System;

namespace DiceKingdoms.Game
{
	[Serializable]
	public abstract class BuildingTypeProducer : BuildingType
	{
		public abstract ResourceAmount Yield(Island island, Building building);
	}
}
