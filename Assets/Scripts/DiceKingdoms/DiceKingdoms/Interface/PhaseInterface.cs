using DiceKingdoms.Game;
using JetBrains.Annotations;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// HUD screen of one turn phase. Its TurnPhase enables it on Enter and disables it on Exit (clients only);
	// Data = the local player's island data, bound when the match starts.
	public abstract class PhaseInterface<TData, TIslandState> : MonoBehaviour, IPhaseInterface where TData : PhaseData<TData, TIslandState> where TIslandState : IPhaseIslandState<TIslandState>, new()
	{
		[Header("Phase Interface")]
		[SerializeField]
		[CanBeNull]
		private PhaseBanner banner;

		public TData Data { get; set; }

		public IPhaseData PhaseData => Data;

		public ITurnPhase TurnPhase => Data.turnPhase;

		public GameState GameState => Data.GameState;

		public Island Island => Data.Island;

		public Player Owner => Data.Owner;

		public float? BannerDuration => banner != null ? banner.Duration : (float?)null;

		public abstract bool AllowSkip { get; }

		public virtual void OnDataInit()
		{
		}

		public TData IslandData(Island island)
		{
			return (TData)TurnPhase.PhaseData(island);
		}

		public virtual void Enter()
		{
			if (banner != null)
			{
				banner.Enable();
			}
		}

		public abstract void Sync();
	}
}
