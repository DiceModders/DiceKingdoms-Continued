namespace DiceKingdoms.Game
{
	public class WinData : PhaseData<WinData, WinIslandState>
	{
		// Always true, as in the original.
		public override bool NothingToDo => true;

		// As in the original: the phase's applied win (cast like the original: this data belongs to the WinPhase).
		public WinPhase.WinState? StateWin => ((WinPhase)turnPhase).StateWin;

		protected override void Reset()
		{
		}

		protected override void OnRejoinClient()
		{
		}
	}
}
