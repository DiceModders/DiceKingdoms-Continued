using System;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The wheel of revival window (Revive 1.0.1 ReviveWindow.cs): opens by itself for every new vote / stage; who lost the castle, the wheel, the
	/// odds, the question with Yes / No for the voters, the countdown and tally (once a second while voting), the result after the wheel stopped.
	/// The top-bar button shows while a vote (or its result) exists in the running match. Display only: the host decides.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class ReviveUi : MonoBehaviour
	{
		private const string WindowKey = "revive.window";

		private static readonly Color Full = new Color(0.47f, 0.70f, 0.38f);
		private static readonly Color NoCulture = new Color(0.55f, 0.70f, 0.86f);
		private static readonly Color Fresh = new Color(0.93f, 0.74f, 0.28f);
		private static readonly Color Out = new Color(0.62f, 0.21f, 0.22f);

		private static Texture2D wheelTexture, pointerTexture, iconTexture;
		private static ReviveOutcome[] texturedFaces, iconFaces;
		private static Sprite icon;
		private static float angle;
		private static int turnedSeq = -1, shownSeq = -1;
		private static bool hooked;
		private static ModWheelView view;
		private static Action redraw;

		private Action refresh;
		private Action<bool> onFeature;

		private static string T(string key, params object[] values) => BuiltInTexts.T(BuiltInMods.Revive, key, values);

		internal static void Install()
		{
			if (hooked) return;
			hooked = true;
			ModMatch.Started += () =>
			{
				angle = 0f;
				turnedSeq = -1;
				shownSeq = -1;
			};
			ModMatch.Ended += () => ModWindow.Find(WindowKey)?.Close();
			ReviveFeature.Changed += OnState;
			ReviveFeature.BallotsChanged += () => redraw?.Invoke();
		}

		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<ReviveUi>(true) != null) return;
			GameObject b = ModHudButtons.Add(hud, "Revive", ButtonSprite(), Toggle, 23);
			if (b != null) b.AddComponent<ReviveUi>();
		}

		private void Awake()
		{
			refresh = Refresh;
			onFeature = _ => Refresh();
			ModMatch.Started += refresh;
			ModMatch.Ended += refresh;
			ReviveFeature.Changed += refresh;
			ModFeatures.Revive.Changed += onFeature;
			ModTexts.LanguageChanged += refresh;
			Refresh();
		}

		private void OnDestroy()
		{
			ModMatch.Started -= refresh;
			ModMatch.Ended -= refresh;
			ReviveFeature.Changed -= refresh;
			ModFeatures.Revive.Changed -= onFeature;
			ModTexts.LanguageChanged -= refresh;
		}

		private void Refresh()
		{
			bool running = ReviveFeature.On && ModLobby.MatchRunning;
			ReviveVoteState s = ReviveFeature.Current;
			bool show = running && s != null && s.Stage != ReviveStage.None;
			ModHudButtons.SetTooltip(gameObject, T("window.tooltip"));
			if (show) ModHudButtons.SetIcon(gameObject, ButtonSprite());
			if (gameObject.activeSelf != show) gameObject.SetActive(show);
			if (!running) ModWindow.Find(WindowKey)?.Close();
		}

		/// <summary>The top-bar button's icon: the game's culture icon, as the Revive mod's button ("culture").</summary>
		private static Sprite ButtonSprite() => ModUi.ResourceIcon(DiceKingdoms.Game.Resource.CULTURE, "culture") ?? WheelIcon();

		// ------------------------------------------------------------------ art

		private static Color[] ColorsOf(ReviveOutcome[] faces)
		{
			Color[] colors = new Color[faces.Length];
			for (int i = 0; i < faces.Length; i++)
				colors[i] = faces[i] switch { ReviveOutcome.Full => Full, ReviveOutcome.NoCulture => NoCulture, ReviveOutcome.Fresh => Fresh, _ => Out };
			return colors;
		}

		/// <summary>The dead player's castle on "without culture", cottage on "fresh start" (their civilization and colour).</summary>
		private static Sprite[] IconsOf(ReviveOutcome[] faces, Player dead)
		{
			Sprite castle = BuildingIcon(dead, true), cottage = BuildingIcon(dead, false);
			Sprite[] icons = new Sprite[faces.Length];
			for (int i = 0; i < faces.Length; i++)
				icons[i] = faces[i] == ReviveOutcome.NoCulture ? castle : faces[i] == ReviveOutcome.Fresh ? cottage : faces[i] == ReviveOutcome.Full ? castle : null;
			return icons;
		}

		private static Sprite BuildingIcon(Player p, bool castle)
		{
			try
			{
				Island island = p != null ? p.Island : null;
				BuildingTypes types = ModBalance.BuildingTypesAsset;
				if (island == null || types == null) return null;
				BuildingType type = castle ? types.castle : types.cottage;
				BuildingVisual visual = island.Skins != null ? island.Skins.GetBuildingVisualPrefab(type) : null;
				return visual != null ? visual.Icon(p.Color) : null;
			}
			catch (Exception) { return null; }
		}

		private static Sprite WheelIcon()
		{
			ReviveOutcome[] faces = ReviveFeature.Faces;
			if (icon == null || iconFaces != faces)
			{
				if (iconTexture != null) Destroy(iconTexture);
				iconTexture = ModWheelArt.Disc(96, ColorsOf(faces));
				icon = ModWheelArt.SpriteOf(iconTexture);
				iconFaces = faces;
			}
			return icon;
		}

		private static Texture2D WheelTexture()
		{
			ReviveOutcome[] faces = ReviveFeature.Faces;
			if (wheelTexture == null || texturedFaces != faces)
			{
				if (wheelTexture != null) Destroy(wheelTexture);
				wheelTexture = ModWheelArt.Disc(384, ColorsOf(faces));
				texturedFaces = faces;
			}
			if (pointerTexture == null) pointerTexture = ModWheelArt.Pointer(48, 28);
			return wheelTexture;
		}

		private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

		// ------------------------------------------------------------------ the window

		private static void Toggle()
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
			ReviveVoteState s = ReviveFeature.Current;
			if (s == null || s.Stage == ReviveStage.None || !ReviveFeature.On || !ModLobby.MatchRunning)
			{
				ModWindow.Find(WindowKey)?.Close();
				return;
			}
			Open();
			if (s.Stage == ReviveStage.Spin && turnedSeq != s.Seq) Spin(s);
			redraw?.Invoke();
			ModClock.EverySecond(s.Stage == ReviveStage.Vote ? redraw : null);
		}

		private static void Open()
		{
			ReviveVoteState s = ReviveFeature.Current;
			if (!ReviveFeature.On || s == null || s.Stage == ReviveStage.None || ModWindow.Find(WindowKey) != null) return;
			SettingSetInterface narrow = ModUi.NarrowTemplate();
			ModWindow w = ModWindow.Open(WindowKey, T("window.title"), new Vector2(narrow != null ? 520f : 800f, 780f), Build, bodyTemplate: narrow);
			if (w == null) return;
			w.FitHeight(560f, 900f);
			w.Closed += () =>
			{
				view = null;
				redraw = null;
				ModClock.EverySecond(null);
			};
			ModClock.EverySecond(s.Stage == ReviveStage.Vote ? redraw : null);
		}

		private static void Build(ModWindow w)
		{
			ReviveVoteState s0 = ReviveFeature.Current;
			if (s0 == null) return;
			SettingSetInterface body = w.Body;
			bool narrow = w.Narrow;
			Label who = ModRows.Info(body, string.Empty, narrow, Color.white);
			view = ModWheelView.Add(body.Holder, WheelTexture(), pointerTexture, 250f);
			ModWheelArt.AddIcons(view.Picture, IconsOf(ReviveFeature.Faces, ReviveFeature.Find(s0.Dead)), 19f);
			// a wheel that already turned (or stood still) for this vote is shown at its face
			if (s0.Stage == ReviveStage.Spin && turnedSeq == s0.Seq) angle = ModWheelView.FaceAngle(s0.Face, ReviveFeature.FaceCount);
			view.Turn(angle);
			Label result = ModRows.Info(body, string.Empty, narrow, Color.white);
			ModRows.Info(body, T("window.odds", Hex(Full), Hex(NoCulture), Hex(Fresh), Hex(Out),
				ReviveFeature.Percent(ReviveOutcome.Full), ReviveFeature.Percent(ReviveOutcome.NoCulture), ReviveFeature.Percent(ReviveOutcome.Fresh),
				ReviveFeature.Percent(ReviveOutcome.Out)), narrow);
			Label question = ModRows.Info(body, string.Empty, narrow, Color.white);
			ButtonLabel yes = ModRows.ButtonRow(body, T("window.yes"), T("window.yes"), () => ReviveFeature.Cast(true));
			ButtonLabel no = ModRows.ButtonRow(body, T("window.no"), T("window.no"), () => ReviveFeature.Cast(false));
			Label status = ModRows.Info(body, string.Empty, narrow);
			void Redraw()
			{
				ReviveVoteState s = ReviveFeature.Current;
				if (s == null) return;
				string name = ModUi.NameOf(ReviveFeature.Find(s.Dead));
				bool own = s.Dead == ReviveFeature.LocalId;
				bool voting = s.Stage == ReviveStage.Vote;
				bool canVote = ReviveFeature.CanVote;
				who.SetText(ModRows.Raw(own ? T("window.youLost") : T("window.lost", name)));
				SetRowShown(yes, canVote);
				SetRowShown(no, canVote);
				bool? my = ReviveFeature.MyBallot;
				question.SetText(ModRows.Raw(!voting ? string.Empty
					: canVote ? T("window.question", name)
					: my == true ? T("window.votedYes")
					: my == false ? T("window.votedNo")
					: own ? T("window.you")
					: T("window.watch")));
				string text;
				if (voting)
				{
					(int y, int n) = ReviveFeature.Count();
					text = T("window.left", ReviveFeature.SecondsLeft) + "\n" + T("window.tally", y, n, s.Voters.Count);
				}
				else if (s.Stage == ReviveStage.Fail) text = T("window.failed", s.Yes, s.No, name);
				else if (s.Stage == ReviveStage.Spin) text = T("window.passed", s.Yes, s.Voters.Count);
				else text = string.Empty;
				status.SetText(ModRows.Raw(text));
				bool turning = view != null && view.Picture != null && view.Picture.TryGetComponent(out ModWheelSpin spin) && spin.Running;
				if (s.Stage == ReviveStage.Spin && shownSeq == s.Seq && s.Face >= 0)
					result.SetText(ModRows.Raw(T("result." + ReviveFeature.Faces[s.Face].ToString().ToLowerInvariant(), name)));
				else result.SetText(ModRows.Raw(s.Stage == ReviveStage.Spin && turning ? T("window.turning") : string.Empty));
				if (!voting) ModClock.EverySecond(null);
			}
			redraw = Redraw;
			Redraw();
		}

		private static void SetRowShown(ButtonLabel button, bool shown)
		{
			if (button == null) return;
			SettingEntryInterface entry = button.GetComponentInParent<SettingEntryInterface>(true);
			GameObject row = entry != null ? entry.gameObject : button.gameObject;
			if (row.activeSelf != shown) row.SetActive(shown);
		}

		/// <summary>The vote passed: turn the wheel to the host's face (late, e.g. after a rejoin: no show, the face at once).</summary>
		private static void Spin(ReviveVoteState s)
		{
			turnedSeq = s.Seq;
			shownSeq = -1;
			if (view == null || view.Picture == null || s.Face < 0 || ReviveFeature.Age > 6f)
			{
				angle = ModWheelView.FaceAngle(s.Face, ReviveFeature.FaceCount);
				view?.Turn(angle);
				shownSeq = s.Seq;
				return;
			}
			ModWheelView v = view;
			int n = s.Seq;
			v.SpinTo(s.Face, ReviveFeature.FaceCount, 7f, () =>
			{
				angle = v.Angle;
				shownSeq = n;
				redraw?.Invoke();
			});
		}
	}
}
