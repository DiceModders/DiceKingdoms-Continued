using System;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Upkeep window (Upkeep 1.0.3 Panel.cs): a top-bar button while a match with the rule on runs; three ticks (pay the guard towers,
	/// pay the lighthouses, guard towers eat first: they count from the next turn), the Cathedral offering (build phase) and this turn's
	/// status. Redraws on the game's phase changes, the build interface showing / hiding, a charge / offering and a language change.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class UpkeepUi : MonoBehaviour
	{
		private const string WindowKey = "upkeep.panel";
		private static ModIdentity Mod => BuiltInMods.Upkeep;

		private Action refresh;
		private Action<MatchPhase> onPhase;
		private Action<bool> onFeature;
		private GameObject button;

		private static string T(string key, params object[] values) => BuiltInTexts.T(Mod, key, values);

		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<UpkeepUi>(true) != null) return;
			GameObject b = ModHudButtons.Add(hud, "Upkeep", ModUi.ResourceIcon(Resource.FOOD, "food"), Toggle, 21); // the mod's "food" icon
			if (b == null) return;
			b.AddComponent<UpkeepUi>().button = b;
		}

		private void Awake()
		{
			refresh = Refresh;
			onPhase = _ => Refresh();
			onFeature = _ => Refresh();
			ModMatch.Started += refresh;
			ModMatch.Ended += refresh;
			ModMatch.PhaseEntered += onPhase;
			ModFeatures.Upkeep.Changed += onFeature;
			ModTexts.LanguageChanged += refresh;
			Refresh();
		}

		private void OnDestroy()
		{
			ModMatch.Started -= refresh;
			ModMatch.Ended -= refresh;
			ModMatch.PhaseEntered -= onPhase;
			ModFeatures.Upkeep.Changed -= onFeature;
			ModTexts.LanguageChanged -= refresh;
		}

		private void Refresh()
		{
			bool show = UpkeepFeature.On;
			if (button == null) button = gameObject;
			ModHudButtons.SetTooltip(button, T("panel.tooltip"));
			if (button.activeSelf != show) button.SetActive(show);
			if (!show) ModWindow.Find(WindowKey)?.Close();
		}

		public static void Toggle()
		{
			if (ModWindow.Find(WindowKey) != null)
			{
				ModWindow.Find(WindowKey).Close();
				return;
			}
			if (!UpkeepFeature.On) return;
			SettingSetInterface narrow = ModUi.NarrowTemplate();
			ModWindow w = ModWindow.Open(WindowKey, T("panel.title"), new Vector2(narrow != null ? 520f : 800f, 470f), Build, bodyTemplate: narrow);
			if (w != null) w.FitHeight(300f, 640f);
		}

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			bool narrow = w.Narrow;
			ModSettings s = SettingSets.Instance != null ? SettingSets.Instance.modSettings : null;
			ModRows.Info(body, T("panel.help"), narrow, Color.white);
			Action r1 = null, r2 = null, r3 = null;
			if (s != null)
			{
				// "[x] text" over the whole width (as the mod's toggles), not a label column left of the tick
				ModUi.Toggle(body, T("panel.payTowers", UpkeepFeature.TowerFood), () => s.upkeepPayTowers.Value, v => UpkeepFeature.SetChoice(s.upkeepPayTowers, v), out r1, true);
				ModUi.Toggle(body, T("panel.payLighthouses", UpkeepFeature.LighthouseCost), () => s.upkeepPayLighthouses.Value, v => UpkeepFeature.SetChoice(s.upkeepPayLighthouses, v), out r2, true);
				ModUi.Toggle(body, T("panel.towersFirst"), () => s.upkeepTowersFirst.Value, v => UpkeepFeature.SetChoice(s.upkeepTowersFirst, v), out r3, true);
			}
			// the offering: its text, then its own centred button (the mod: separator, paragraph, button, separator, status)
			ModRows.Separator(body, narrow);
			Label offerText = ModRows.Info(body, string.Empty, narrow, Color.white);
			ButtonLabel offer = ModRows.CenterButton(body, T("panel.offer"), () =>
			{
				BuildInterface build = BuildInterface.Shown;
				if (build == null || build.Data == null) return;
				int made = UpkeepFeature.PlanOfferings(build.Data);
				build.RefreshButtons();
				DevLog.Info($"[Mods] upkeep offering: {made} Cathedral(s)");
			}, narrow ? 240f : 320f);
			ModRows.Separator(body, narrow);
			Label status = ModRows.Info(body, string.Empty, narrow);
			void Redraw()
			{
				r1?.Invoke();
				r2?.Invoke();
				r3?.Invoke();
				Island island = Player.LocalPlayer != null ? Player.LocalPlayer.Island : null;
				int cathedrals = UpkeepFeature.Cathedrals(island).Count;
				int offered = UpkeepFeature.OfferedForNextHarvest(island);
				bool canOffer = BuildInterface.Shown != null && ModMatch.Phase == MatchPhase.Build && cathedrals > offered;
				offerText.SetText(ModRows.Raw(cathedrals == 0 ? T("panel.noCathedral")
					: offered > 0 ? T("panel.offered", offered, cathedrals)
					: T("panel.offerHelp", UpkeepFeature.OfferGold, cathedrals)));
				if (offer != null) offer.Interactable = canOffer;
				(int towers, int lights, bool now) = UpkeepFeature.Unpaid(island);
				status.SetText(ModRows.Raw(!now ? T("panel.fromNextTurn") : towers + lights == 0 ? T("panel.allPaid") : T("panel.unpaid", towers, lights)));
			}
			Redraw();
			Action redraw = Redraw;
			Action<MatchPhase> phase = _ => Redraw();
			ModUi.Bind(w, () => UpkeepFeature.Changed += redraw, () => UpkeepFeature.Changed -= redraw);
			ModUi.Bind(w, () => BuildInterface.ShownChanged += redraw, () => BuildInterface.ShownChanged -= redraw);
			ModUi.Bind(w, () => ModMatch.PhaseEntered += phase, () => ModMatch.PhaseEntered -= phase);
			ModUi.Bind(w, () => ModTexts.LanguageChanged += w.Rebuild, () => ModTexts.LanguageChanged -= w.Rebuild);
		}
	}
}
