using System;

namespace DiceKingdoms.Game
{
	// Producer with a fixed yield per harvest (Farm). Lock-step.
	[Serializable]
	public class BuildingTypeProducerFixed : BuildingTypeProducer
	{
		public ResourceAmount yield;

		public override ResourceAmount Yield(Island island, Building building)
		{
			return yield;
		}
	}
}
