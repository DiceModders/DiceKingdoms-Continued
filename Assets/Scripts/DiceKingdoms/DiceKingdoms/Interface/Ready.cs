using System;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// Ready button = skip the rest of the phase. When the phase already counts the local island as ready
	// (nothing to do) it skips by itself, which is how the host learns it (SkipRPC).
	public class Ready : MonoBehaviour
	{
		[Serializable]
		public struct SpriteSwap
		{
			public Image image;

			public Sprite normalSprite;

			public Sprite hooveredSprite;

			public Sprite disabledSprite;
		}

		[SerializeField]
		private BaseButton readyButton;

		[SerializeField]
		private SpriteSwap[] spriteSwaps;

		private Interface @interface;

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			readyButton.onClick += OnClick;
			readyButton.onStateChange += OnStateChange;
		}

		private void OnClick()
		{
			ITurnPhase phase = @interface.GameState.TurnPhase;
			if (phase != null && @interface.Island != null)
			{
				phase.PhaseData(@interface.Island).Skip();
			}
		}

		private void OnStateChange(BaseButton.State _, BaseButton.State state)
		{
			for (int i = 0; i < spriteSwaps.Length; i++)
			{
				SpriteSwap swap = spriteSwaps[i];
				Sprite sprite;
				switch (state)
				{
					case BaseButton.State.DISABLED:
						sprite = swap.disabledSprite;
						break;
					case BaseButton.State.READY:
						sprite = swap.normalSprite;
						break;
					case BaseButton.State.HOVERED:
					case BaseButton.State.PRESSED:
						sprite = swap.hooveredSprite;
						break;
					default:
						throw new ArgumentOutOfRangeException(nameof(state), state, null);
				}
				swap.image.sprite = sprite;
			}
		}

		protected void Update()
		{
			ITurnPhase phase = @interface.GameState.TurnPhase;
			if (phase == null)
			{
				return;
			}
			Island island = @interface.Island;
			if (island == null)
			{
				// Rebuild: spectator without island (the original threw here).
				readyButton.Interactable = false;
				return;
			}
			bool ready = phase.IsReady(island);
			if (ready)
			{
				IPhaseData data = phase.PhaseData(island);
				if (!data.HasSkipped)
				{
					data.Skip();
				}
			}
			readyButton.Interactable = phase.State == PhaseState.ACTIVE
				&& phase.TimeSinceEnter > phase.BannerDuration
				&& !ready
				&& phase.Interface.AllowSkip;
		}
	}
}
