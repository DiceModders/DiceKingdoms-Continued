namespace DiceKingdoms.Game
{
	public interface IPhaseData
	{
		bool HasSkipped { get; }

		Island Island { get; }

		GameState GameState { get; }

		bool NothingToDo { get; }

		void Skip();

		void Enter(bool restore);

		void Exit();

		void Rejoin(Player player);
	}
}
