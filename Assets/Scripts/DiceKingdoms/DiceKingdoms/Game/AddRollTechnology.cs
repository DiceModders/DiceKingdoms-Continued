using System;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class AddRollTechnology : IconTechnology
	{
		public int addedRolls;

		public override void OnLearn(Island island)
		{
		}
	}
}
