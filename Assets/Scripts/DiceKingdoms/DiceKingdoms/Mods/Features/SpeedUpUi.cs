using System;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Speed-up window and its top-bar button (laid out like the Revive window): the current speed, the vote's question with Yes / No for the
	/// voters, the countdown and tally (once a second while voting), the result, and for the current game host a "start a vote" button with the
	/// reason when it cannot (cooldown, a vote running). The button is the host's (it follows a host change); the other players see it only
	/// while a vote is open, to bring the window back. The window opens by itself for every new vote. Display only: the host decides.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class SpeedUpUi : MonoBehaviour
	{
		private const string WindowKey = "speedup.window";

		private static Sprite icon;
		private static Texture2D iconTexture;
		private static bool hooked;
		private static int shownSeq = -1;
		private static Action redraw;

		private Action refresh;
		private Action<bool> onFeature;
		private Action<MatchPhase> onPhase;

		private static string T(string key, params object[] values) => SpeedUpFeature.T(key, values);

		internal static void Install()
		{
			if (hooked) return;
			hooked = true;
			ModMatch.Started += () => shownSeq = -1;
			ModMatch.Ended += () => ModWindow.Find(WindowKey)?.Close();
			SpeedUpFeature.Changed += OnState;
			SpeedUpFeature.BallotsChanged += () => redraw?.Invoke();
		}

		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<SpeedUpUi>(true) != null) return;
			// order 24: after Upkeep 21 / Casino 22 / Revive 23, before Next host 30
			// drawn in the colour of the game's own bar icons (their sprites are a light grey, not white)
			GameObject b = ModHudButtons.Add(hud, "Speed-up", Icon(ModHudButtons.BarIconColour(hud)), Toggle, 24);
			if (b != null) b.AddComponent<SpeedUpUi>();
		}

		private void Awake()
		{
			refresh = Refresh;
			onFeature = _ => Refresh();
			onPhase = _ => Refresh();
			ModMatch.Started += refresh;
			ModMatch.Ended += refresh;
			ModMatch.Rejoined += refresh;
			ModMatch.PhaseEntered += onPhase;
			SpeedUpFeature.Changed += refresh;
			ModFeatures.SpeedUp.Changed += onFeature;
			ModTexts.LanguageChanged += refresh;
			Refresh();
		}

		private void OnDestroy()
		{
			ModMatch.Started -= refresh;
			ModMatch.Ended -= refresh;
			ModMatch.Rejoined -= refresh;
			ModMatch.PhaseEntered -= onPhase;
			SpeedUpFeature.Changed -= refresh;
			ModFeatures.SpeedUp.Changed -= onFeature;
			ModTexts.LanguageChanged -= refresh;
		}

		/// <summary>Shown to the current game host while the rule is on; to the others only while a vote is open.</summary>
		private void Refresh()
		{
			bool running = SpeedUpFeature.On && ModLobby.MatchRunning;
			SpeedUpState s = SpeedUpFeature.Current;
			// the host with the rule on; everybody while a vote is open or while the game runs at another speed (also set by the host's console)
			bool changed = SpeedUpFeature.Synced && SpeedUpFeature.CurrentFactor != 1f;
			bool show = (running && (SpeedUpFeature.IsHost || (s != null && s.Stage == SpeedStage.Vote))) || changed;
			ModHudButtons.SetTooltip(gameObject, T("button.tooltip", Speed(SpeedUpFeature.CurrentFactor)));
			if (gameObject.activeSelf != show) gameObject.SetActive(show);
			if (!running && !changed) ModWindow.Find(WindowKey)?.Close();
			redraw?.Invoke();
		}

		private static string Speed(float factor) => factor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

		// ------------------------------------------------------------------ the icon: a "fast forward" sign drawn like the game's white bar icons

		private static Color iconColour = Color.white;

		/// <summary>The icon in the last colour asked (white before any bar measured it).</summary>
		public static Sprite Icon() => Icon(iconColour);

		/// <summary>
		/// Two triangles pointing right in <paramref name="colour"/> (the game's bar icons are flat signs in one light grey); made once per colour,
		/// readable, so its size can be measured.
		/// </summary>
		public static Sprite Icon(Color colour)
		{
			if (icon != null && iconColour == colour) return icon;
			iconColour = colour;
			Color32 c32 = colour;
			const int size = 128;
			iconTexture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "speed-up icon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
			Color32[] px = new Color32[size * size];
			// two triangles side by side, each 48 wide and 72 high, touching at the middle (4x4 supersampling for clean edges)
			float h = 36f, w = 48f, cx = size * 0.5f, cy = size * 0.5f;
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
				{
					int hits = 0;
					for (int sy = 0; sy < 4; sy++)
						for (int sx = 0; sx < 4; sx++)
						{
							float fx = x + (sx + 0.5f) / 4f, fy = y + (sy + 0.5f) / 4f;
							float dy = Mathf.Abs(fy - cy);
							for (int t = 0; t < 2; t++)
							{
								float left = cx - w + t * w; // first triangle from cx - 48 to cx, second from cx to cx + 48
								float u = fx - left;
								if (u >= 0f && u <= w && dy <= h * (1f - u / w)) { hits++; break; }
							}
						}
					byte a = (byte)Mathf.RoundToInt(hits * 255f / 16f);
					px[y * size + x] = new Color32(c32.r, c32.g, c32.b, a);
				}
			iconTexture.SetPixels32(px);
			iconTexture.Apply(true, false);
			icon = Sprite.Create(iconTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
			icon.name = "speed-up";
			return icon;
		}

		// ------------------------------------------------------------------ the window

		public static void Toggle()
		{
			ModWindow open = ModWindow.Find(WindowKey);
			if (open != null)
			{
				open.Close();
				return;
			}
			Open();
		}

		private static void OnState()
		{
			SpeedUpState s = SpeedUpFeature.Current;
			if (!SpeedUpFeature.Synced)
			{
				ModWindow.Find(WindowKey)?.Close();
				return;
			}
			// a new vote opens the window by itself (once per vote)
			if (s != null && s.Stage == SpeedStage.Vote && shownSeq != s.Seq)
			{
				shownSeq = s.Seq;
				Open();
			}
			redraw?.Invoke();
			SpeedUpClock.Tick = s != null && s.Stage == SpeedStage.Vote ? redraw : null;
		}

		private static void Open()
		{
			if (!SpeedUpFeature.Synced || ModWindow.Find(WindowKey) != null) return;
			SettingSetInterface narrow = ModUi.NarrowTemplate();
			ModWindow w = ModWindow.Open(WindowKey, T("window.title"), new Vector2(narrow != null ? 520f : 800f, 520f), Build, bodyTemplate: narrow);
			if (w == null) return;
			w.FitHeight(360f, 720f);
			w.Closed += () =>
			{
				redraw = null;
				SpeedUpClock.Tick = null;
			};
		}

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			bool narrow = w.Narrow;
			Label speed = ModRows.Info(body, string.Empty, narrow, Color.white);
			Label question = ModRows.Info(body, string.Empty, narrow, Color.white);
			ButtonLabel yes = ModRows.ButtonRow(body, T("window.yes"), T("window.yes"), () => SpeedUpFeature.Cast(true));
			ButtonLabel no = ModRows.ButtonRow(body, T("window.no"), T("window.no"), () => SpeedUpFeature.Cast(false));
			Label status = ModRows.Info(body, string.Empty, narrow);
			ModRows.Separator(body, narrow);
			ButtonLabel start = ModRows.CenterButton(body, T("window.start"), () => SpeedUpFeature.StartVote(), narrow ? 280f : 340f);
			Label why = ModRows.Info(body, string.Empty, narrow);
			ModRows.Info(body, T("window.help", SpeedUpFeature.AutoVoteTurn, SpeedUpFeature.CooldownTurns), narrow);
			void Redraw()
			{
				SpeedUpState s = SpeedUpFeature.Current;
				speed.SetText(ModRows.Raw(T("window.now", Speed(SpeedUpFeature.CurrentFactor))));
				bool voting = s != null && s.Stage == SpeedStage.Vote;
				bool canVote = SpeedUpFeature.CanVote;
				SetRowShown(yes, canVote);
				SetRowShown(no, canVote);
				bool set = s != null && s.Stage == SpeedStage.Set;
				string ask = s == null || s.Stage == SpeedStage.None || set ? string.Empty
					: s.Target == 1 ? T("window.questionNormal") : T("window.questionFaster", s.Target);
				string by = s == null || s.Stage == SpeedStage.None ? string.Empty
					: set ? T("window.set", ModUi.NameOf(SpeedUpFeature.Find(s.Starter)), Speed(s.HasPending ? s.Pending.Factor : s.Current.Factor))
					: s.Starter == 0 ? T("window.byTurn", SpeedUpFeature.AutoVoteTurn)
					: T("window.byHost", ModUi.NameOf(SpeedUpFeature.Find(s.Starter)));
				bool? my = SpeedUpFeature.MyBallot;
				string line = !voting ? string.Empty
					: canVote ? string.Empty
					: my == true ? T("window.votedYes")
					: my == false ? T("window.votedNo")
					: T("window.watch");
				question.SetText(ModRows.Raw(string.Join("\n", new[] { by, ask, line }).Trim('\n')));
				string text;
				if (voting)
				{
					(int y, int n) = SpeedUpFeature.Count();
					text = T("window.left", SpeedUpFeature.SecondsLeft) + "\n" + T("window.tally", y, n, s.Voters.Count);
				}
				else if (s != null && s.Stage == SpeedStage.Passed) text = T(s.Target == 1 ? "window.passedNormal" : "window.passed", s.Yes, s.Voters.Count, s.Target);
				else if (s != null && s.Stage == SpeedStage.Failed) text = T("window.failed", s.Yes, s.No);
				else text = string.Empty;
				status.SetText(ModRows.Raw(text));
				status.gameObject.SetActive(text.Length > 0);
				// the host's part
				bool host = SpeedUpFeature.IsHost;
				if (start != null)
				{
					SetRowShown(start, host);
					ModRows.SetButtonText(start, SpeedUpFeature.NextTarget == 1 ? T("window.startNormal") : T("window.startFaster", SpeedUpFeature.NextTarget), 18f);
				}
				string reason = host ? SpeedUpFeature.WhyNot() : null;
				if (start != null) start.Interactable = host && reason == null;
				why.SetText(ModRows.Raw(host ? reason ?? string.Empty : T("window.hostOnly")));
				why.gameObject.SetActive(host ? reason != null : !voting);
			}
			redraw = Redraw;
			Redraw();
			SpeedUpState now = SpeedUpFeature.Current;
			SpeedUpClock.Tick = now != null && now.Stage == SpeedStage.Vote ? redraw : null;
			Action phase = Redraw;
			Action<MatchPhase> onPhase = _ => Redraw();
			ModUi.Bind(w, () => ModMatch.PhaseEntered += onPhase, () => ModMatch.PhaseEntered -= onPhase);
			ModUi.Bind(w, () => ModLobby.Changed += phase, () => ModLobby.Changed -= phase);
			ModUi.Bind(w, () => ModTexts.LanguageChanged += w.Rebuild, () => ModTexts.LanguageChanged -= w.Rebuild);
		}

		private static void SetRowShown(Component button, bool shown)
		{
			if (button == null) return;
			SettingEntryInterface entry = button.GetComponentInParent<SettingEntryInterface>(true);
			GameObject row = entry != null ? entry.gameObject : button.transform.parent != null && button.transform.parent.name == "button" ? button.transform.parent.gameObject : button.gameObject;
			if (row.activeSelf != shown) row.SetActive(shown);
		}
	}
}
