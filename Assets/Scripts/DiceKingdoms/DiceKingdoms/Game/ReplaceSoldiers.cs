using System;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class ReplaceSoldiers : IconTechnology
	{
		public Unit.Family unitFamily;

		public Unit.Type unitType;

		public override void OnLearn(Island island)
		{
		}
	}
}
