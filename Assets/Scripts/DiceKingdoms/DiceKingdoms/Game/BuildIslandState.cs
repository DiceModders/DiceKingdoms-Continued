using System.Collections.Generic;

namespace DiceKingdoms.Game
{
	// Actions planned on one island this build phase (sent to a reconnecting client with RejoinClientRPC).
	public class BuildIslandState : IPhaseIslandState<BuildIslandState>
	{
		public List<BuildData.Action> Actions { get; } = new List<BuildData.Action>();

		public void CopyFrom(BuildIslandState other)
		{
			Actions.Clear();
			Actions.AddRange(other.Actions);
		}
	}
}
