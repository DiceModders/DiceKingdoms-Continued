using DiceKingdoms.Game;

namespace DiceKingdoms.Interface
{
	public interface IPhaseInterface
	{
		IPhaseData PhaseData { get; }

		bool AllowSkip { get; }

		void OnDataInit();
	}
}
