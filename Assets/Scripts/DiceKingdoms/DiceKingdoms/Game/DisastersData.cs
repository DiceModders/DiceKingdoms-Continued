using UnityEngine;

namespace DiceKingdoms.Game
{
	// Disasters phase island data: players have nothing to do (the island counts as ready once the banner is gone).
	[RequireComponent(typeof(Island))]
	public class DisastersData : PhaseData<DisastersData, DisastersIslandState>
	{
		public override bool NothingToDo => true;

		protected override void Reset()
		{
		}

		protected override void OnRejoinClient()
		{
		}
	}
}
