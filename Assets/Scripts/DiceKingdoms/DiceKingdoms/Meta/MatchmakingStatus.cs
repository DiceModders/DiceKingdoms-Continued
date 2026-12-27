using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class MatchmakingStatus : MonoBehaviour
	{
		public readonly struct Status
		{
			public StatusKind Kind { get; }

			public int PlayerCount { get; }

			public int Seconds { get; }

			public Status(StatusKind kind, int playerCount, int seconds)
			{
				Kind = kind;
				PlayerCount = playerCount;
				Seconds = seconds;
			}

			public bool Equals(Status other) => Kind == other.Kind && PlayerCount == other.PlayerCount && Seconds == other.Seconds;

			public override bool Equals(object obj) => obj is Status other && Equals(other);

			public override int GetHashCode() => ((int)Kind * 397 ^ PlayerCount) * 397 ^ Seconds;
		}

		public enum StatusKind
		{
			STOPPED = 0,
			SEARCHING = 1,
			STARTING = 2
		}

		[SerializeField]
		[Header("References")]
		private GameObject loadingIndicator;

		[SerializeField]
		private GameObject background;

		[SerializeField]
		private Label statusLabel;

		private Status lastRenderedStatus;

		private Status status;

		/// <summary>Player count shown as "current/TARGET" (MainMenu's quick-match target).</summary>
		private const int TARGET_PLAYERS = 6;

		protected void Awake()
		{
			// Starts STOPPED: hides the scene's placeholder ("Joining Lobby") box.
			status = default;
			RenderStatus(status);
			lastRenderedStatus = status;
		}

		/// <summary>Renders only when the status changed (the original compared every frame in Update).</summary>
		public void SetStatus(Status status)
		{
			this.status = status;
			if (status.Equals(lastRenderedStatus))
				return;
			RenderStatus(status);
			lastRenderedStatus = status;
		}

		/// <summary>STOPPED hides the box; SEARCHING / STARTING show "{state} - {players}/6 - m:ss".</summary>
		private void RenderStatus(Status status)
		{
			loadingIndicator.SetActive(status.Kind != StatusKind.STOPPED);
			background.SetActive(this.status.Kind != StatusKind.STOPPED);
			StructuredText text;
			switch (status.Kind)
			{
				case StatusKind.STOPPED:
					text = StructuredText.EMPTY;
					break;
				case StatusKind.SEARCHING:
					text = new StructuredText($"{ITextElement.L("main-menu.matchmaking.searching")} - {status.PlayerCount}/{TARGET_PLAYERS} - {RenderSeconds(status.Seconds)}");
					break;
				case StatusKind.STARTING:
					text = new StructuredText($"{ITextElement.L("main-menu.matchmaking.starting")} - {status.PlayerCount}/{TARGET_PLAYERS} - {RenderSeconds(status.Seconds)}");
					break;
				default:
					throw new System.ArgumentOutOfRangeException();
			}
			statusLabel.SetText(text);
		}

		private static string RenderSeconds(int seconds)
		{
			System.TimeSpan span = System.TimeSpan.FromSeconds(seconds);
			return string.Format("{0}:{1:00}", span.Minutes, span.Seconds);
		}
	}
}
