using System.Collections.Generic;

namespace DiceKingdoms.Game
{
	// Start phase state of one player: start buildings still to place and the ones placed this phase.
	public class StartIslandState : IPhaseIslandState<StartIslandState>
	{
		public List<BuildingType> BuildingsToPlace { get; } = new List<BuildingType>();

		public List<Building> PlacedBuildings { get; } = new List<Building>();

		public void CopyFrom(StartIslandState other)
		{
			BuildingsToPlace.Clear();
			BuildingsToPlace.AddRange(other.BuildingsToPlace);
			PlacedBuildings.Clear();
			PlacedBuildings.AddRange(other.PlacedBuildings);
		}
	}
}
