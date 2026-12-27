using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;
using UiButton = UnityEngine.UI.Button;
using UiImage = UnityEngine.UI.Image;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Tweaks "Next host" as the mod showed it (NextHost.cs): an icon button in the match's top-right bar (next to the game's
	/// back-to-menu button), shown only to the lobby host while Tweaks is on, that opens the "Next host" window: a help line, a drop-down
	/// (Automatic + the other lobby members) and a status line. The choice goes through <see cref="TweaksFeature.ChooseNextHost"/>, which writes
	/// it into the game's host candidate list at once, so it counts when the host leaves the match. English texts (the mod's own).
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class NextHostUi : MonoBehaviour
	{
		private const string WindowKey = "tweaks.nexthost";

		/// <summary>The mod's texts (texts.json nexthost.*) in the game's language.</summary>
		private static string T(string key) => BuiltInTexts.T(BuiltInMods.Tweaks, key);

		private Action onChange;
		private Action<bool> onFeature;

		/// <summary>Adds the button to the top-right bar of the match HUD (once): a copy of the bar's own icon button with the host icon.</summary>
		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<NextHostUi>(true) != null) return;
			// Outside the bar's layout (ModHudButtons: a row just left of the bar, with the other built-in mods' buttons): the game's buttons
			// keep exactly their places and sizes. Order 30: right-most of the mod buttons (UiKit order: Upkeep 21, Casino 22).
			GameObject copy = ModHudButtons.Add(hud, "Next Host", HostSprite(), ToggleWindow, 30);
			if (copy == null) return;
			copy.AddComponent<NextHostUi>();
		}

		private static Sprite HostSprite()
		{
			foreach (StartGamePlayerEntry entry in FindObjectsByType<StartGamePlayerEntry>(FindObjectsInactive.Include, FindObjectsSortMode.None))
			{
				Sprite s = entry.HostIconSprite;
				if (s != null) return s;
			}
			return null;
		}

		private void Awake()
		{
			onChange = Refresh;
			onFeature = _ => Refresh();
			ModLobby.Changed += onChange;
			ModFeatures.Tweaks.Changed += onFeature;
			ModTexts.LanguageChanged += onChange;
			Refresh();
		}

		private void OnDestroy()
		{
			ModLobby.Changed -= onChange;
			ModFeatures.Tweaks.Changed -= onFeature;
			ModTexts.LanguageChanged -= onChange;
		}

		private static bool Shown => ModFeatures.Tweaks.Available && ModFeatures.Tweaks.IsOn && ModLobby.InLobby && ModLobby.IsHost;

		private void Refresh()
		{
			ModHudButtons.SetTooltip(gameObject, T("nexthost.tooltip"));
			bool shown = Shown;
			if (gameObject.activeSelf != shown) gameObject.SetActive(shown);
			if (!shown) ModWindow.Find(WindowKey)?.Close();
		}

		// ------------------------------------------------------------------ window

		/// <summary>
		/// A small window (the mod's was 420 x 260): the lobby settings panel's narrow rows (when it is in the scene) and a height that fits its
		/// three rows.
		/// </summary>
		public static void ToggleWindow()
		{
			StartGame start = FindFirstObjectByType<StartGame>(FindObjectsInactive.Include);
			SettingSetInterface narrow = start != null ? start.LobbySettingsPanel : null;
			ModWindow w = ModWindow.Toggle(WindowKey, T("nexthost.title"), new Vector2(narrow != null ? 500f : 800f, 300f), Build, narrow);
			if (w != null) w.FitHeight(240f, 520f);
		}

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			bool narrow = w.Narrow;
			ModRows.Info(body, T("nexthost.help"), narrow, Color.white);
			Dropdown dropdown = ModRows.DropdownRow(body, T("nexthost.title"), out RuleChoiceWidget _);
			Label status = ModRows.Info(body, string.Empty, narrow);
			if (dropdown == null) return;
			bool filling = false;
			void Fill()
			{
				List<(StructuredText label, object value)> entries = new List<(StructuredText, object)> { (ModRows.Raw(T("nexthost.automatic")), 0UL) };
				IReadOnlyList<LobbyMember> members = ModLobby.Members;
				for (int i = 0; i < members.Count; i++)
					if (!members[i].IsLocal) entries.Add((ModRows.Raw(members[i].Name), members[i].SteamId));
				filling = true;
				dropdown.SetEntries(entries);
				dropdown.SelectedValue = TweaksFeature.NextHostChoice;
				filling = false;
			}
			void Status(string text) => status.SetText(ModRows.Raw(text));
			dropdown.onSelect = selected =>
			{
				if (filling || !(selected is ulong id) || id == TweaksFeature.NextHostChoice) return;
				Status(TweaksFeature.ChooseNextHost(id) switch
				{
					TweaksFeature.NextHostResult.Automatic => T("nexthost.auto"),
					TweaksFeature.NextHostResult.Done => T("nexthost.done"),
					TweaksFeature.NextHostResult.Left => T("nexthost.left"),
					_ => T("nexthost.saved")
				});
			};
			Fill();
			Status(TweaksFeature.NextHostChoice == 0 ? T("nexthost.auto") : T("nexthost.set"));
			Action refill = Fill;
			Action changed = () =>
			{
				Fill();
				if (TweaksFeature.NextHostChoice == 0) Status(T("nexthost.auto"));
			};
			ModLobby.Changed += refill;
			TweaksFeature.NextHostChanged += changed;
			w.Unbind.Add(() =>
			{
				ModLobby.Changed -= refill;
				TweaksFeature.NextHostChanged -= changed;
			});
		}
	}
}
