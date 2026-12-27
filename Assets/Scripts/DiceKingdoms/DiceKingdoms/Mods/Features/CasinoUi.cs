using System;
using System.Collections.Generic;
using System.Globalization;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Casino's windows (Casino 1.0.2 WheelWindow.cs, SettingsWindow.cs, CasinoPanel.cs, WheelArt.cs), in the game's window style:
	/// <list type="bullet">
	/// <item>Wheel of fortune (match): top-bar button while the rule is on, and the build bar's research button while a Casino is selected; the wheel
	/// with its 20 faces, the odds, the Spin button (build phase, with a Casino, no pending spin, after the cooldown, enough gold) and the status.
	/// The wheel turns only when its face is known (the disasters phase after the spin), 3 to 5 turns in 7 s, the mod's own animation and
	/// nothing more (no near-miss tricks); the game's disasters wait for it on the spinner's screen only.</item>
	/// <item>Casino settings (lobby): [Open] on the Casino's line of the lobby list: the rule's tick, the chances and amounts with - / + and
	/// "Default" (host, before the match), and a picture of the wheel those chances make.</item>
	/// </list>
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class CasinoUi : MonoBehaviour
	{
		private const string WheelKey = "casino.wheel";
		private const string SettingsKey = "casino.settings";

		private static readonly Color Jackpot = new Color(0.93f, 0.74f, 0.28f);
		private static readonly Color Win = new Color(0.47f, 0.70f, 0.38f);
		private static readonly Color Nothing = new Color(0.93f, 0.88f, 0.77f);
		private static readonly Color Nothing2 = new Color(0.86f, 0.80f, 0.67f);
		private static readonly Color Bad = new Color(0.89f, 0.49f, 0.31f);
		private static readonly Color Catastrophe = new Color(0.62f, 0.21f, 0.22f);

		private static Texture2D wheelTexture, pointerTexture, iconTexture;
		private static CasinoFeature.Outcome[] texturedFaces, iconFaces;
		private static Sprite icon;
		private static float angle;
		private static int shownFace = -1;
		private static bool hooked;

		private Action refresh;
		private Action<MatchPhase> onPhase;
		private Action<bool> onFeature;

		private static string T(string key, params object[] values) => BuiltInTexts.T(BuiltInMods.Casino, key, values);

		// ------------------------------------------------------------------ install (lobby window hook, result handler)

		internal static void Install()
		{
			if (hooked) return;
			hooked = true;
			KnownRules.CasinoSet rules = CasinoFeature.Rules;
			if (rules == null) return;
			LobbyGroup group = rules.On.Group;
			if (group != null) group.CustomWindow = ToggleSettings;
			CasinoFeature.LocalResult += Show;
			ModMatch.Started += () =>
			{
				shownFace = -1;
				angle = 0f;
			};
			ModLobby.FrozenChanged += () => { if (ModLobby.RulesFrozen) ModWindow.Find(SettingsKey)?.Close(); };
		}

		// ------------------------------------------------------------------ the top-bar button

		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<CasinoUi>(true) != null) return;
			GameObject b = ModHudButtons.Add(hud, "Casino", ButtonSprite(), ToggleWheel, 22);
			if (b != null) b.AddComponent<CasinoUi>();
		}

		private void Awake()
		{
			refresh = Refresh;
			onPhase = _ => Refresh();
			onFeature = _ => Refresh();
			ModMatch.Started += refresh;
			ModMatch.Ended += refresh;
			ModMatch.PhaseEntered += onPhase;
			ModFeatures.Casino.Changed += onFeature;
			ModTexts.LanguageChanged += refresh;
			Refresh();
		}

		private void OnDestroy()
		{
			ModMatch.Started -= refresh;
			ModMatch.Ended -= refresh;
			ModMatch.PhaseEntered -= onPhase;
			ModFeatures.Casino.Changed -= onFeature;
			ModTexts.LanguageChanged -= refresh;
		}

		private void Refresh()
		{
			bool show = CasinoFeature.On && ModLobby.MatchRunning;
			ModHudButtons.SetTooltip(gameObject, T("window.tooltip"));
			if (show) ModHudButtons.SetIcon(gameObject, ButtonSprite());
			if (gameObject.activeSelf != show) gameObject.SetActive(show);
			if (!show) ModWindow.Find(WheelKey)?.Close();
		}

		/// <summary>The top-bar button's icon: the game's gold icon, as the Casino mod's button ("gold").</summary>
		private static Sprite ButtonSprite() => ModUi.ResourceIcon(DiceKingdoms.Game.Resource.GOLD, "gold") ?? WheelIcon();

		// ------------------------------------------------------------------ art

		private static Color[] ColorsOf(CasinoFeature.Outcome[] faces)
		{
			Color[] colors = new Color[faces.Length];
			for (int i = 0; i < faces.Length; i++)
			{
				colors[i] = faces[i] switch
				{
					CasinoFeature.Outcome.Jackpot => Jackpot,
					CasinoFeature.Outcome.Gold => Win,
					CasinoFeature.Outcome.Each => Win,
					CasinoFeature.Outcome.Robbers => Bad,
					CasinoFeature.Outcome.Fire => Bad,
					CasinoFeature.Outcome.Catastrophe => Catastrophe,
					_ => i % 2 == 0 ? Nothing : Nothing2
				};
			}
			return colors;
		}

		/// <summary>The game's own icons on the faces (the disaster icons; gold / each: the gold coin / food of the resource sprites when found).</summary>
		private static Sprite[] IconsOf(CasinoFeature.Outcome[] faces)
		{
			Disasters d = ModUi.Disasters;
			Sprite[] icons = new Sprite[faces.Length];
			for (int i = 0; i < faces.Length; i++)
			{
				icons[i] = d == null ? null : faces[i] switch
				{
					CasinoFeature.Outcome.Jackpot => d.tsunami != null ? d.tsunami.icon : null,
					CasinoFeature.Outcome.Catastrophe => d.meteorite != null ? d.meteorite.icon : null,
					CasinoFeature.Outcome.Robbers => d.robbers != null ? d.robbers.icon : null,
					CasinoFeature.Outcome.Fire => d.fire != null ? d.fire.icon : null,
					_ => null
				};
			}
			return icons;
		}

		/// <summary>A small wheel of this match's faces (top-bar button, research button while a Casino is selected).</summary>
		public static Sprite WheelIcon()
		{
			CasinoFeature.Outcome[] faces = CasinoFeature.Faces;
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
			CasinoFeature.Outcome[] faces = CasinoFeature.Faces;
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

		// ------------------------------------------------------------------ the wheel window

		public static void ToggleWheel()
		{
			ModWindow open = ModWindow.Find(WheelKey);
			if (open != null)
			{
				open.Close();
				return;
			}
			OpenWheel();
		}

		private static ModWheelView view;
		private static Label result;

		public static void OpenWheel()
		{
			if (ModWindow.Find(WheelKey) != null || !CasinoFeature.On) return;
			SettingSetInterface narrow = ModUi.NarrowTemplate();
			ModWindow w = ModWindow.Open(WheelKey, T("window.title"), new Vector2(narrow != null ? 520f : 800f, 760f), BuildWheel, bodyTemplate: narrow);
			if (w != null)
			{
				w.FitHeight(560f, 860f);
				w.Closed += () =>
				{
					view = null;
					result = null;
					CasinoFeature.Release(); // closed while turning: the disasters must not wait
				};
			}
		}

		private static void BuildWheel(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			bool narrow = w.Narrow;
			Texture2D disc = WheelTexture();
			view = ModWheelView.Add(body.Holder, disc, pointerTexture, 260f);
			ModWheelArt.AddIcons(view.Picture, IconsOf(CasinoFeature.Faces), 19f * 260f / 270f);
			view.Turn(angle);
			result = ModRows.Info(body, string.Empty, narrow, Color.white);
			ModRows.Info(body, T("window.odds", Hex(Jackpot), Hex(Win), Hex(Nothing), Hex(Bad), Hex(Catastrophe),
				CasinoFeature.Percent(CasinoFeature.Outcome.Jackpot), CasinoFeature.Percent(CasinoFeature.Outcome.Gold, CasinoFeature.Outcome.Each),
				CasinoFeature.WinGold, CasinoFeature.WinEach, CasinoFeature.Percent(CasinoFeature.Outcome.Nothing),
				CasinoFeature.Percent(CasinoFeature.Outcome.Robbers, CasinoFeature.Outcome.Fire), CasinoFeature.Percent(CasinoFeature.Outcome.Catastrophe)), narrow, Color.white);
			ButtonLabel spin = ModRows.ButtonRow(body, T("window.spin", CasinoFeature.Stake), T("window.spin", CasinoFeature.Stake), () =>
			{
				BuildInterface build = BuildInterface.Shown;
				bool ok = build != null && CasinoFeature.PlanSpin(build.Data);
				if (build != null) build.RefreshButtons();
				DevLog.Info("[Mods] casino spin: " + (ok ? "made" : "refused"));
			});
			Label status = ModRows.Info(body, string.Empty, narrow);
			Label resultLine = result;
			void Redraw()
			{
				Island island = Player.LocalPlayer != null ? Player.LocalPlayer.Island : null;
				bool hasCasino = CasinoType.Find(island != null ? island.grid : null) >= 0;
				(bool pending, int nextTurn, int _, int _) = CasinoFeature.StateFor(island);
				int turn = ModMatch.Turn;
				int gold = island != null && island.statistics != null ? island.statistics.Storage.stored.gold : 0;
				bool build = BuildInterface.Shown != null && ModMatch.Phase == MatchPhase.Build;
				bool canSpin = hasCasino && !pending && turn >= nextTurn && gold >= CasinoFeature.Stake && build;
				if (spin != null) spin.Interactable = canSpin;
				string text = !hasCasino ? T("window.noCasino")
					: pending ? T("window.pending")
					: turn < nextTurn ? T("window.cooldown", nextTurn - turn)
					: ModMatch.Phase != MatchPhase.Build ? T("window.buildOnly")
					: gold < CasinoFeature.Stake ? T("window.noGold", CasinoFeature.Stake)
					: T("window.ready", CasinoFeature.Cooldown);
				status.SetText(ModRows.Raw(text));
				bool turning = view != null && view.Picture != null && view.Picture.TryGetComponent(out ModWheelSpin s) && s.Running;
				if (resultLine != null)
				{
					if (shownFace >= 0) resultLine.SetText(ModRows.Raw(T("result." + CasinoFeature.Faces[shownFace].ToString().ToLowerInvariant())));
					else resultLine.SetText(ModRows.Raw(turning ? T("window.turning") : string.Empty));
				}
			}
			Redraw();
			Action redraw = Redraw;
			Action<MatchPhase> phase = _ => Redraw();
			ModUi.Bind(w, () => CasinoFeature.Changed += redraw, () => CasinoFeature.Changed -= redraw);
			ModUi.Bind(w, () => BuildInterface.ShownChanged += redraw, () => BuildInterface.ShownChanged -= redraw);
			ModUi.Bind(w, () => ModMatch.PhaseEntered += phase, () => ModMatch.PhaseEntered -= phase);
			redrawWheel = redraw;
			w.Unbind.Add(() => redrawWheel = null);
		}

		private static Action redrawWheel;

		/// <summary>The local player's face came: open the window and let the wheel turn to it (then the held disasters run).</summary>
		private static void Show(int face, CasinoFeature.Outcome outcome)
		{
			OpenWheel();
			shownFace = -1;
			if (view == null || view.Picture == null)
			{
				shownFace = face;
				redrawWheel?.Invoke();
				CasinoFeature.Release();
				return;
			}
			ModWheelView v = view;
			v.SpinTo(face, CasinoFeature.Faces.Length, 7f, () =>
			{
				angle = v.Angle;
				shownFace = face;
				redrawWheel?.Invoke();
				CasinoFeature.Release();
			});
			redrawWheel?.Invoke();
		}

		// ------------------------------------------------------------------ the settings window (lobby)

		public static void ToggleSettings()
		{
			ModWindow open = ModWindow.Find(SettingsKey);
			if (open != null)
			{
				open.Close();
				return;
			}
			ModWindow w = ModWindow.Open(SettingsKey, T("settings.title"), new Vector2(800f, 780f), BuildSettings);
			if (w != null) w.FitHeight(520f, 900f);
		}

		private static void BuildSettings(ModWindow w)
		{
			KnownRules.CasinoSet rules = CasinoFeature.Rules;
			if (rules == null) return;
			SettingSetInterface body = w.Body;
			List<Action> refreshers = new List<Action>();
			List<ButtonLabel> edit = new List<ButtonLabel>();
			AbstractSettingInterface tick = ModUi.Toggle(body, rules.On.Title, () => rules.On.Live, v => rules.On.TrySet(v), out Action tickRefresh);
			refreshers.Add(tickRefresh);
			if (!string.IsNullOrEmpty(rules.On.Description)) ModRows.Info(body, rules.On.Description, false);
			Label status = ModRows.Info(body, string.Empty, false, Color.white);
			ModWheelView picture = ModWheelView.Add(body.Holder, WheelTexture(), pointerTexture, 200f);
			Label sum = ModRows.Info(body, string.Empty, false);
			(LobbyRule<int> rule, string unit)[] numbers =
			{
				(rules.Jackpot, "%"), (rules.Win, "%"), (rules.Bad, "%"), (rules.Catastrophe, "%"),
				(rules.Stake, ""), (rules.Cooldown, ""), (rules.WinGold, ""), (rules.WinEach, "")
			};
			ButtonLabel template = ModRows.ButtonTemplate(body);
			for (int i = 0; i < numbers.Length; i++)
			{
				LobbyRule<int> rule = numbers[i].rule;
				string unit = numbers[i].unit;
				RectTransform area = ModRows.WidgetArea(ModRows.Entry(body, rule.Title));
				(ButtonLabel minus, Label value, ButtonLabel plus) = ModRows.Stepper(body, template, area, 0f, 0f, 70f, d => Step(rule, d * rule.Step, status));
				ButtonLabel reset = ModRows.NewButton(template, area, T("settings.default"), () => rule.TrySet(rule.Default));
				float from = ModRows.StepperWidth(70f) + 6f;
				ModRows.Place(reset, 0f, 0f, from, from + 130f);
				edit.Add(minus);
				edit.Add(plus);
				edit.Add(reset);
				refreshers.Add(() =>
				{
					value.SetText(ModRows.Raw(rule.Live.ToString(CultureInfo.InvariantCulture) + unit));
					value.Color = rule.Live == rule.Default ? Color.white : ModRows.Gold;
					if (CasinoFeature.IsChance(rule) && CasinoFeature.ChanceSum + rule.Step > 100) plus.Interactable = false;
				});
			}
			ButtonLabel all = ModRows.Bar(body, T("settings.allDefault"), () =>
			{
				for (int i = 0; i < numbers.Length; i++) numbers[i].rule.TrySet(numbers[i].rule.Default);
			});
			edit.Add(all);
			CasinoFeature.Outcome[] drawn = null;
			void Refresh()
			{
				bool editable = rules.On.Editable;
				for (int i = 0; i < edit.Count; i++)
					if (edit[i] != null) edit[i].Interactable = editable;
				if (tick != null)
				{
					UnityEngine.UI.Selectable sel = tick.GetComponentInChildren<UnityEngine.UI.Selectable>(true);
					if (sel != null) sel.interactable = editable;
				}
				for (int i = 0; i < refreshers.Count; i++) refreshers[i]?.Invoke();
				status.SetText(ModRows.Raw((rules.On.Live ? string.Empty : T("settings.ruleOff") + " ") + (editable ? T("settings.host") : T("settings.readonly"))
					+ (CasinoFeature.ChanceSum > 100 ? " " + T("settings.over", CasinoFeature.ChanceSum) : string.Empty)));
				CasinoFeature.Outcome[] faces = CasinoFeature.Faces;
				if (drawn != faces)
				{
					drawn = faces;
					picture.SetDisc(WheelTexture());
					ModWheelArt.AddIcons(picture.Picture, IconsOf(faces), 13f);
				}
				sum.SetText(ModRows.Raw(T("settings.sum",
					CasinoFeature.Percent(CasinoFeature.Outcome.Jackpot), CasinoFeature.Percent(CasinoFeature.Outcome.Gold, CasinoFeature.Outcome.Each),
					CasinoFeature.Percent(CasinoFeature.Outcome.Nothing), CasinoFeature.Percent(CasinoFeature.Outcome.Robbers, CasinoFeature.Outcome.Fire),
					CasinoFeature.Percent(CasinoFeature.Outcome.Catastrophe))));
			}
			Refresh();
			Action refresh = Refresh;
			Action<bool> onTick = _ => Refresh();
			Action<int> onNumber = _ => Refresh();
			ModUi.Bind(w, () => rules.On.Changed += onTick, () => rules.On.Changed -= onTick);
			for (int i = 0; i < numbers.Length; i++)
			{
				LobbyRule<int> r = numbers[i].rule;
				ModUi.Bind(w, () => r.Changed += onNumber, () => r.Changed -= onNumber);
			}
			ModUi.Bind(w, () => ModLobby.Changed += refresh, () => ModLobby.Changed -= refresh);
			ModUi.Bind(w, () => ModLobby.FrozenChanged += refresh, () => ModLobby.FrozenChanged -= refresh);
		}

		/// <summary>SettingsWindow.Step: a chance only goes up while the four together stay at 100 % or less.</summary>
		private static void Step(LobbyRule<int> rule, int delta, Label status)
		{
			int next = Math.Clamp(rule.Live + delta, rule.Min, rule.Max);
			if (delta > 0 && CasinoFeature.IsChance(rule))
			{
				int room = 100 - (CasinoFeature.ChanceSum - rule.Live);
				if (next > room) next = Math.Max(rule.Live, room - room % Math.Max(1, rule.Step));
				if (next == rule.Live)
				{
					status.SetText(ModRows.Raw(T("settings.full")));
					return;
				}
			}
			if (!rule.TrySet(next)) status.SetText(ModRows.Raw(T("settings.hostOnly")));
		}
	}
}
