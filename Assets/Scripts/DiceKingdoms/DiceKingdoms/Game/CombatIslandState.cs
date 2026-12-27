using System.Collections.Generic;

namespace DiceKingdoms.Game
{
	// One island's combat phase state: docks still free this turn, soldiers already planned, planned attacks and (at
	// the end of the phase) the deployments of the fight on this island. Sent whole on rejoin (CombatSerialization).
	public class CombatIslandState : IPhaseIslandState<CombatIslandState>
	{
		public List<Building.Id> AvailableDocks { get; } = new List<Building.Id>();

		public int DeployedUnits { get; set; }

		public List<CombatData.AttackPlan> PlannedAttacks { get; } = new List<CombatData.AttackPlan>();

		public List<Deployment> Deployments { get; } = new List<Deployment>();

		public void CopyFrom(CombatIslandState other)
		{
			AvailableDocks.Clear();
			AvailableDocks.AddRange(other.AvailableDocks);
			DeployedUnits = other.DeployedUnits;
			PlannedAttacks.Clear();
			PlannedAttacks.AddRange(other.PlannedAttacks);
			Deployments.Clear();
			Deployments.AddRange(other.Deployments);
		}
	}
}
