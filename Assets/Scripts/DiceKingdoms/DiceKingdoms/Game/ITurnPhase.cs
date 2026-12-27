using DiceKingdoms.Interface;

namespace DiceKingdoms.Game
{
	public interface ITurnPhase
	{
		string Name { get; }

		float BannerDuration { get; }

		float TimeLimit { get; }

		PhaseState State { get; }

		float TimeSinceEnter { get; }

		float TimeRemaining { get; }

		float TimeSinceSync { get; }

		float TimeRemainingSync { get; }

		IPhaseInterface Interface { get; }

		// The clock of every phase: network time scaled by the speed cheat.
		static float Time => DiceKingdoms.Meta.Cheats.NetworkTime();

		void Enter(bool restore);

		void Sync();

		void Exit();

		void Rejoin(Player player);

		IPhaseData PhaseData(Island island);

		bool IsReady(Island island);

		bool IsReady();

		bool IsSynced();

		bool ShouldSkip();
	}
}
