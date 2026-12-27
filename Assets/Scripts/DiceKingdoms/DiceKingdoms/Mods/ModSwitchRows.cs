using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>The Settings window's tabs (one panel per setting set).</summary>
	public enum SettingsPage
	{
		Game,
		Video,
		Audio,
		Input
	}

	/// <summary>
	/// The built-in mods' rows in the Settings window, each on the tab it belongs to (only features whose code is in the rebuild), after the game's
	/// own rows: Game = the gameplay features' on/off switches and Tweaks' "Interface tweaks" (chat / event log numbers, History); Video = looks
	/// switches (Europe Reskin); Input = Tweaks' build keys next to the game's own key bindings. Bound to the real settings in
	/// <see cref="ModSettings"/>, saved with the other sets when the window closes.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class ModSwitchRows : MonoBehaviour
	{
		private static readonly Dictionary<SettingsPage, SettingSetInterface> panels = new Dictionary<SettingsPage, SettingSetInterface>();

		private SettingSetInterface panel;
		private SettingsPage page;
		private Action onList;
		private Action onLanguage;

		/// <summary>
		/// Adds the mods' rows of <paramref name="page"/> to that tab's panel (once). The panel's Generated event is joined HERE, not in Awake:
		/// a tab that is not shown is an inactive object, so a component added to it gets its Awake only when the tab is first opened - after the
		/// panel's own OnEnable has already generated its rows (component order), which made the mods' rows appear only on the second open.
		/// </summary>
		public static void AttachTo(SettingSetInterface panel, SettingsPage page = SettingsPage.Game)
		{
			if (panel == null || panel.GetComponent<ModSwitchRows>() != null) return;
			ModSwitchRows rows = panel.gameObject.AddComponent<ModSwitchRows>();
			rows.page = page;
			rows.Hook(panel);
			panels[page] = panel;
			// rows the panel generated before (it was open already): add ours now
			if (panel.isActiveAndEnabled && panel.SettingSet != null) panel.Regenerate();
		}

		/// <summary>The tab a feature's on/off switch is shown on: looks-only features under Video, the others under Game.</summary>
		public static SettingsPage PageOf(BuiltInFeature feature) => feature == ModFeatures.EuropeReskin ? SettingsPage.Video : SettingsPage.Game;

		/// <summary>The panel of a tab, when the Settings window attached it.</summary>
		public static SettingSetInterface PanelOf(SettingsPage page) => panels.TryGetValue(page, out SettingSetInterface p) && p != null ? p : null;

		private bool hooked;

		private void Awake() => Hook(GetComponent<SettingSetInterface>());

		/// <summary>Joins the panel's events once (from AttachTo at once; Awake only as a fallback).</summary>
		private void Hook(SettingSetInterface target)
		{
			if (hooked || target == null) return;
			hooked = true;
			panel = target;
			panel.Generated += Build;
			onList = () =>
			{
				if (panel != null) panel.Regenerate(); // only does something while the tab is open
			};
			ModFeatures.ListChanged += onList;
			// titles are in the game's language; rebuilt one frame later (the language drop-down of the Game panel is still handling its click);
			// a closed tab regenerates by itself (with the new texts) when it is opened
			onLanguage = () =>
			{
				if (this != null && isActiveAndEnabled) StartCoroutine(RegenerateNextFrame());
			};
			ModTexts.LanguageChanged += onLanguage;
		}

		private System.Collections.IEnumerator RegenerateNextFrame()
		{
			yield return null;
			if (panel != null) panel.Regenerate();
		}

		private void OnDestroy()
		{
			if (panel != null) panel.Generated -= Build;
			ModFeatures.ListChanged -= onList;
			ModTexts.LanguageChanged -= onLanguage;
		}

		private void Build(SettingSetInterface target) => Build(target, page);

		/// <summary>The mods' rows of one tab (also called by the screenshot harness).</summary>
		public static void Build(SettingSetInterface target, SettingsPage page)
		{
			SettingSets sets = SettingSets.Instance;
			if (sets == null || sets.modSettings == null) return;
			if (target.TryGetPrefab(typeof(bool), out AbstractSettingInterface prefab))
			{
				IReadOnlyList<BuiltInFeature> features = ModFeatures.All;
				bool header = false;
				for (int i = 0; i < features.Count; i++)
				{
					BuiltInFeature feature = features[i];
					SettingSet.Setting<bool> setting = sets.modSettings.SwitchOf(feature);
					if (!feature.Available || setting == null || PageOf(feature) != page) continue;
					if (!header)
					{
						target.AddHeader(ModRows.Raw("Built-in mods"));
						header = true;
					}
					SettingEntryInterface entry = target.AddEntry(ModRows.Raw(feature.Mod.Name));
					entry.InstantiateContent(prefab).BindSetting(setting);
				}
			}
			try
			{
				// Tweaks 1.0.1 put its block into Settings > Game; the rebuild puts its two keys under Input with the game's own bindings
				if (page == SettingsPage.Game) TweaksQol.BuildGameSettings(target);
				else if (page == SettingsPage.Input) TweaksQol.BuildInputSettings(target);
			}
			catch (Exception e) { Debug.LogException(e); }
		}
	}
}
