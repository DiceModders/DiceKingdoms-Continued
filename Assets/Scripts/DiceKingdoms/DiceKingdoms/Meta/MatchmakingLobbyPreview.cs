using DiceKingdoms.Interface;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Quick-match lobby preview: member avatars plus the "start anyways" / "fill with AIs" votes.
	/// The votes are this member's lobby member data, "True"/"False" (bool.ToString), written only when
	/// the local toggle changes; the owner reads them (MainMenu start rule, host RefreshMatchmaking).
	/// </summary>
	public class MatchmakingLobbyPreview : MonoBehaviour
	{
		/// <summary>Member data keys read by the lobby owner (crossplay: exact).</summary>
		private const string START_ANYWAYS_KEY = "matchmaking_start_anyways";

		private const string FILL_AI_KEY = "matchmaking_fill_ai";

		/// <summary>Slots below this index stay visible as empty slots.</summary>
		private const int SHOWN_EMPTY_SLOTS = 6;

		[SerializeField]
		[Header("References")]
		private Toggle startAnywaysToggle;

		[SerializeField]
		private Toggle fillAIToggle;

		[SerializeField]
		private GameObject[] visuals;

		private FriendVisual[] memberVisuals;

		private Lobby? lobbyOpt;

		private StatefulText<(int current, int max)> startAnywaysStateful;

		private StatefulText<(int current, int max)> fillAIStateful;

		/// <summary>Set every matchmaking update (0.1 s) by MainMenu; null hides the preview.</summary>
		public Lobby? Lobby
		{
			set
			{
				lobbyOpt = value;
				bool shown = value.HasValue;
				for (int i = 0; i < visuals.Length; i++)
					visuals[i].SetActive(shown);
				if (!shown)
					return;

				Lobby lobby = value.Value;
				int slot = 0;
				int startAnyways = 0;
				int fillAi = 0;
				foreach (Friend member in lobby.Members)
				{
					if (lobby.GetMemberData(member, START_ANYWAYS_KEY) == bool.TrueString)
						startAnyways++;
					if (lobby.GetMemberData(member, FILL_AI_KEY) == bool.TrueString)
						fillAi++;
					if (slot < memberVisuals.Length)
					{
						FriendVisual visual = memberVisuals[slot++];
						visual.gameObject.SetActive(true);
						visual.FriendId = member.Id;
					}
				}
				for (; slot < memberVisuals.Length; slot++)
				{
					FriendVisual visual = memberVisuals[slot];
					bool emptySlot = slot < SHOWN_EMPTY_SLOTS;
					visual.gameObject.SetActive(emptySlot);
					if (emptySlot)
						visual.FriendId = default;
				}

				Friend me = new Friend(SteamClient.SteamId);
				startAnywaysToggle.Value = lobby.GetMemberData(me, START_ANYWAYS_KEY) == bool.TrueString;
				fillAIToggle.Value = lobby.GetMemberData(me, FILL_AI_KEY) == bool.TrueString;
				int memberCount = lobby.MemberCount;
				startAnywaysStateful.State = (startAnyways, Mathf.Max(2, memberCount));
				fillAIStateful.State = (fillAi, (memberCount + 1) / 2);
			}
		}

		protected void Awake()
		{
			memberVisuals = GetComponentsInChildren<FriendVisual>(true);
			startAnywaysToggle.onChange += OnStartAnywaysChange;
			fillAIToggle.onChange += OnFillAiChange;
			startAnywaysStateful = new StatefulText<(int current, int max)>((0, 0), RenderStartAnyways);
			startAnywaysStateful.Bind(startAnywaysToggle.Label);
			fillAIStateful = new StatefulText<(int current, int max)>((0, 0), RenderFillAi);
			fillAIStateful.Bind(fillAIToggle.Label);
		}

		private void OnStartAnywaysChange(bool value)
		{
			if (lobbyOpt.HasValue)
				lobbyOpt.Value.SetMemberData(START_ANYWAYS_KEY, value.ToString());
		}

		private void OnFillAiChange(bool value)
		{
			if (lobbyOpt.HasValue)
				lobbyOpt.Value.SetMemberData(FILL_AI_KEY, value.ToString());
		}

		private static StructuredText RenderStartAnyways((int current, int max) state) =>
			new StructuredText($"{ITextElement.L("main-menu.matchmaking.start-anyways")} ({state.current}/{state.max})");

		private static StructuredText RenderFillAi((int current, int max) state) =>
			new StructuredText($"{ITextElement.L("main-menu.matchmaking.fill-ai")} ({state.current}/{state.max})");
	}
}
