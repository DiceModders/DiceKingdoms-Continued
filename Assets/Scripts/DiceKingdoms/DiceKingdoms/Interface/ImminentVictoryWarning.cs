using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// Banner shown when a player is about to win: on every win-state change at a phase start
	// (and again at every build phase while a wonder win is pending). Fades out over its last fadeDuration seconds.
	public class ImminentVictoryWarning : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Label warningLabel;

		[SerializeField]
		private Image background;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[Header("Constants")]
		[SerializeField]
		private float warningDuration;

		[SerializeField]
		private float fadeDuration;

		private WinPhase.WinState? winState;

		private float? warningStartTime;

		private GameState GameState { get; set; }

		protected void Awake()
		{
			GameState = FindObjectOfType<GameState>();
		}

		protected void OnEnable()
		{
			GameState.onEnterPhase += OnEnterPhase;
			GameState.onReset += StopWarning;
			GameState.onEndGame += StopWarning;
		}

		protected void OnDisable()
		{
			GameState.onEnterPhase -= OnEnterPhase;
			GameState.onReset -= StopWarning;
			GameState.onEndGame -= StopWarning;
		}

		protected void Update()
		{
			if (!warningStartTime.HasValue)
			{
				return;
			}
			float end = warningStartTime.Value + warningDuration;
			if (end <= Time.time)
			{
				StopWarning();
				return;
			}
			float alpha = math.clamp((end - Time.time) / fadeDuration, 0f, 1f);
			warningLabel.Alpha = alpha;
			background.color = new Color(1f, 1f, 1f, alpha);
		}

		private void StartWarning()
		{
			if (!winState.HasValue || winState.Value.IsDraw)
			{
				return;
			}
			WinPhase.WinState state = winState.Value;
			warningStartTime = Time.time;
			warningLabel.Alpha = 0f;
			background.color = new Color(0f, 0f, 0f, 0f);
			warningLabel.gameObject.SetActive(true);
			background.gameObject.SetActive(true);

			int turns = state.turn - GameState.TurnCounter;
			StructuredText when = turns < 1
				? new StructuredText($"{ITextElement.L("information.imminent-victory")}")
				: new StructuredText($"{ITextElement.L("information.imminent-victory-turns", new ITextElement.Integer { value = turns })}");
			Player winner = state.winner;
			StructuredText name;
			if (GameState.LobbySettings.Teams)
			{
				name = new StructuredText($"{winner.Team}");
			}
			else
			{
				name = new StructuredText($"{winner}");
			}
			StructuredText text;
			switch (state.reason)
			{
				case WinPhase.WinState.Reason.MILITARY:
					text = new StructuredText($"{Resource.MILITARY} {name} {when} {Resource.MILITARY}");
					break;
				case WinPhase.WinState.Reason.WONDER:
					text = new StructuredText($"{(buildingTypes.wonder, winner)} {name} {when} {(buildingTypes.wonder, winner)}");
					break;
				default:
					throw new System.ArgumentOutOfRangeException();
			}
			warningLabel.SetText(text);
		}

		private void StopWarning()
		{
			// Ends the per-frame fade (the original kept calling StopWarning every frame after expiry).
			warningStartTime = null;
			warningLabel.gameObject.SetActive(false);
			background.gameObject.SetActive(false);
		}

		private void OnEnterPhase()
		{
			ITurnPhase turnPhase = GameState.TurnPhase;
			if (turnPhase is WinPhase)
			{
				return;
			}
			WinPhase.WinState? state = GameState.winPhase.CheckWin();
			bool same = state.HasValue == winState.HasValue && (!state.HasValue || state.Value == winState.Value);
			// An unchanged state only re-warns at a build phase for a pending wonder win.
			if (same && !(turnPhase is BuildPhase && state.HasValue && state.Value.reason == WinPhase.WinState.Reason.WONDER))
			{
				return;
			}
			winState = state;
			if (winState.HasValue)
			{
				StartWarning();
			}
			else
			{
				StopWarning();
			}
		}
	}
}
