using System.Collections.Generic;

namespace DiceKingdoms.Game
{
	// Harvest state of one player: re-rolls left / total and the rolled face of every die (non-zero results only).
	// WIRE: HarvestSerialization (ints, then the dictionary).
	public class HarvestIslandState : IPhaseIslandState<HarvestIslandState>
	{
		public int ReRollsRemaining { get; set; }

		public int TotalReRolls { get; set; }

		public Dictionary<Building.Id, ResourceAmount> Yields { get; } = new Dictionary<Building.Id, ResourceAmount>();

		public void CopyFrom(HarvestIslandState other)
		{
			ReRollsRemaining = other.ReRollsRemaining;
			TotalReRolls = other.TotalReRolls;
			Yields.Clear();
			foreach (KeyValuePair<Building.Id, ResourceAmount> pair in other.Yields)
			{
				Yields[pair.Key] = pair.Value;
			}
		}
	}
}
