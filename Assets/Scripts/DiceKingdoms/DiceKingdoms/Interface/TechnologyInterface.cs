using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using Utility.Input;

namespace DiceKingdoms.Interface
{
	// In-game technology window for one island (own: learn through the available university during the build phase;
	// other players: view only). Shortens the log while open.
	public class TechnologyInterface : ToggleableWindow
	{
		[SerializeField]
		[Header("References")]
		private BaseButton closeButton;

		[SerializeField]
		private InputActionReference closeAction;

		[SerializeField]
		private TechTreeInterface techTreeInterface;

		[SerializeField]
		private GameObject warningHolder;

		[SerializeField]
		private GameObject availableNextTurnHolder;

		[SerializeField]
		private Label warningLabel;

		[SerializeField]
		private Label availableNextTurnLabel;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private GameObject darkBackground;

		[SerializeField]
		private LogInterface logInterface;

		private Interface @interface;

		private TechTree techTree;

		// Rebuild: cached callbacks, and the state last pushed to the tree (it is refreshed on change, not every frame).
		private Action closeHandler;

		private Action<InputAction.CallbackContext> inputClose;

		private Action<Technology> onClickTechnology;

		private int shownLearntCount = -1;

		private bool? shownWarning;

		private bool? shownNextTurn;

		public Island Island { get; set; }

		private GameState GameState => Island.GameState;

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			closeHandler = Close;
			inputClose = InputClose;
			onClickTechnology = OnClickTechnology;
		}

		protected void OnEnable()
		{
			Statistics statistics = Island.statistics;
			Player owner = Island.Owner;
			techTree = statistics.TechTree;
			techTreeInterface.TechTree = techTree;
			techTreeInterface.IsTechnologyLearnt = statistics.IsTechnologyLearnt;
			techTreeInterface.IsTechnologyLearnable = statistics.IsTechnologyLearnable;
			techTreeInterface.IsTechnologyDemoLocked = statistics.IsTechnologyDemoLocked;
			techTreeInterface.PlayerSkins = owner.Skins;
			techTreeInterface.PlayerColor = owner.Color;
			techTreeInterface.OnClickTechnology = onClickTechnology;
			techTreeInterface.Populate();
			shownLearntCount = statistics.LearntTechnologies.Count;
			shownWarning = null;
			shownNextTurn = null;
			closeButton.onClick += closeHandler;
			closeAction.action.AddCallback(inputClose);
			if (Island == @interface.Island)
			{
				warningLabel.Color = colorPalette.LossColor;
				warningLabel.SetText(new StructuredText($"{ITextElement.L("technology.interface.unavailable")}"));
				availableNextTurnLabel.Color = colorPalette.GainColor;
				availableNextTurnLabel.SetText(new StructuredText($"{ITextElement.L("technology.interface.available-next-turn")}"));
			}
			else
			{
				warningLabel.SetText(new StructuredText($"{owner}"));
			}
			darkBackground.SetActive(true);
			logInterface.RequestShorten(this);
			Update();
		}

		protected void OnDisable()
		{
			techTreeInterface.Clear();
			closeButton.onClick -= closeHandler;
			closeAction.action.RemoveCallback(inputClose);
			darkBackground.SetActive(false);
			logInterface.CancelShorten(this);
		}

		// Stored resources and learning availability (own island, build phase ACTIVE, an active university) pushed to the
		// tree (it refreshes itself when they change); learnt technologies changed -> Refresh. Warning when learning is
		// not available; "available next turn" when the own university is new or disabled.
		protected void Update()
		{
			Statistics statistics = Island.statistics;
			techTreeInterface.StoredResources = statistics.Storage.stored;
			BuildData data = null;
			bool own = Island == @interface.Island;
			if (own)
			{
				BuildPhase buildPhase = GameState.buildPhase;
				if (buildPhase.State == PhaseState.ACTIVE)
				{
					data = buildPhase.Data(Island);
				}
			}
			bool learningAvailable = data != null && data.AvailableUniversity.HasValue;
			techTreeInterface.LearningAvailable = learningAvailable;
			int learntCount = statistics.LearntTechnologies.Count;
			if (learntCount != shownLearntCount)
			{
				shownLearntCount = learntCount;
				techTreeInterface.Refresh();
			}
			bool warning = !learningAvailable;
			if (shownWarning != warning)
			{
				shownWarning = warning;
				warningHolder.SetActive(warning);
			}
			bool nextTurn = false;
			if (!learningAvailable && own)
			{
				nextTurn = GameState.buildPhase.Data(Island).UnavailableUniversity.HasValue;
			}
			if (shownNextTurn != nextTurn)
			{
				shownNextTurn = nextTurn;
				availableNextTurnHolder.SetActive(nextTurn);
			}
		}

		private void InputClose(InputAction.CallbackContext context)
		{
			Close();
		}

		// Learns through the available university (planned like any build action).
		private void OnClickTechnology(Technology technology)
		{
			if (!techTreeInterface.LearningAvailable)
			{
				return;
			}
			Statistics statistics = Island.statistics;
			if (statistics.IsTechnologyLearnt(technology) || !statistics.IsTechnologyLearnable(technology))
			{
				return;
			}
			BuildPhase buildPhase = GameState.buildPhase;
			if (buildPhase.State != PhaseState.ACTIVE)
			{
				return;
			}
			BuildData data = buildPhase.Data(Island);
			if (!data.AvailableUniversity.HasValue)
			{
				return;
			}
			@interface.OnOnLearn(technology);
			data.LearnTechnology(data.AvailableUniversity.GetValueOrDefault(), technology);
		}
	}
}
