using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using TMPro;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Presets window (first line of the lobby list), laid out as ModBridge's: help line; the saved presets' drop-down with Load / Delete; a
	/// name field with Save; Copy as code / Paste a code; the tick "Restore my last settings when I host"; the status line. Everybody can save and
	/// copy the current lobby settings; only the host loads or pastes (before the match).
	/// </summary>
	public static class PresetsUi
	{
		private const string WindowKey = "presets.window";
		private const float RowHeight = 42f, Gap = 8f, ButtonWidth = 140f;
		private static string selected;

		private static string T(string key) => ModPresets.T(key);

		public static void Toggle()
		{
			ModWindow open = ModWindow.Find(WindowKey);
			if (open != null) open.Close();
			else Open();
		}

		private static void Open()
		{
			ModWindow w = ModWindow.Open(WindowKey, T("title"), new Vector2(800f, 480f), Build);
			if (w != null) w.FitHeight(400f, 600f);
		}

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			ButtonLabel template = ModRows.ButtonTemplate(body);
			ModRows.Info(body, T("help"), false);

			// the saved presets
			List<string> names = ModPresets.List();
			if (selected == null || !names.Contains(selected)) selected = names.Count > 0 ? names[0] : null;
			RectTransform saved = ModRows.Row(body, "saved", RowHeight);
			Dropdown pick = ModRows.NewDropdown(body, saved, names.Count > 0 ? names : new List<string> { T("none") }, Math.Max(0, names.IndexOf(selected)),
				i => { if (i < names.Count) selected = names[i]; });
			ModRows.Place(pick, 0f, 1f, ModRows.Side, -ModRows.Side - 2f * (ButtonWidth + Gap));
			ButtonLabel load = RightButton(template, saved, T("load"), 1, () => ModPresets.Load(selected));
			ButtonLabel delete = RightButton(template, saved, T("delete"), 0, () => { if (ModPresets.Delete(selected)) w.Rebuild(); });

			// a new one
			RectTransform save = ModRows.Row(body, "save", RowHeight);
			TMP_InputField field = NameField(save);
			ModRows.Place(field, 0f, 1f, ModRows.Side, -ModRows.Side - ButtonWidth - Gap);
			RightButton(template, save, T("save"), 0, () =>
			{
				if (!ModPresets.Save(field.text)) return;
				selected = ModPresets.CleanName(field.text);
				w.Rebuild();
			});

			// the code
			RectTransform code = ModRows.Row(body, "code", RowHeight);
			ModRows.Place(ModRows.NewButton(template, code, T("export"), ModPresets.ExportToClipboard), 0f, 0.5f, ModRows.Side, -Gap * 0.5f);
			ButtonLabel import = ModRows.NewButton(template, code, T("import"), ModPresets.ImportFromClipboard);
			ModRows.Place(import, 0.5f, 1f, Gap * 0.5f, -ModRows.Side);

			RectTransform restore = ModRows.Row(body, "restore", RowHeight);
			Interface.Toggle tick = ModRows.Tick(body, restore, T("restore"), null, 0f, 1f, ModRows.Side, -ModRows.Side, v => ModPresets.RestoreLast = v);
			tick.Value = ModPresets.RestoreLast;
			Label status = ModRows.Info(body, string.Empty, false, Color.white);

			void Refresh()
			{
				bool apply = ModPresets.CanApply;
				pick.Interactable = names.Count > 0;
				load.Interactable = apply && names.Count > 0;
				delete.Interactable = names.Count > 0;
				import.Interactable = apply;
				string result = ModPresets.Status;
				status.SetText(ModRows.Raw(apply ? result : result.Length > 0 ? T("status.hostOnly") + "\n" + result : T("status.hostOnly")));
			}
			Refresh();
			Action refresh = Refresh, close = w.Close, reopen = Open;
			ModUi.Bind(w, () => ModPresets.Changed += refresh, () => ModPresets.Changed -= refresh);
			ModUi.Bind(w, () => ModLobby.Changed += refresh, () => ModLobby.Changed -= refresh);
			ModUi.Bind(w, () => ModLobby.FrozenChanged += close, () => ModLobby.FrozenChanged -= close); // the match starts
			ModUi.Bind(w, () => ModTexts.LanguageChanged += reopen, () => ModTexts.LanguageChanged -= reopen);
		}

		/// <summary>A button at the right end of a row; <paramref name="place"/> counts from the right (0 = the last one).</summary>
		private static ButtonLabel RightButton(ButtonLabel template, RectTransform row, string text, int place, Action click)
		{
			ButtonLabel button = ModRows.NewButton(template, row, text, click);
			float right = -ModRows.Side - place * (ButtonWidth + Gap);
			ModRows.Place(button, 1f, 1f, right - ButtonWidth, right);
			return button;
		}

		/// <summary>The name field: a copy of the game's chat field (the same look), without the chat.</summary>
		private static TMP_InputField NameField(RectTransform row)
		{
			TMP_InputField template = UnityEngine.Object.FindFirstObjectByType<TextField>(FindObjectsInactive.Include).GetComponentInChildren<TMP_InputField>(true);
			GameObject copy = ModRows.CloneInactive(template.gameObject, out GameObject stash);
			foreach (TextField wrapper in copy.GetComponentsInChildren<TextField>(true)) UnityEngine.Object.DestroyImmediate(wrapper);
			ModRows.StripLocalizers(copy);
			copy.transform.SetParent(row, false);
			UnityEngine.Object.DestroyImmediate(stash);
			copy.SetActive(true);
			TMP_InputField field = copy.GetComponent<TMP_InputField>();
			field.onEndEdit.RemoveAllListeners();
			field.onSubmit.RemoveAllListeners();
			field.onValueChanged.RemoveAllListeners();
			field.characterLimit = 60;
			field.lineType = TMP_InputField.LineType.SingleLine;
			field.text = string.Empty;
			if (field.placeholder is TMP_Text hint)
			{
				hint.gameObject.SetActive(true); // the chat field shows none
				hint.text = T("namePlaceholder");
				hint.color = new Color(ModRows.Dim.r, ModRows.Dim.g, ModRows.Dim.b, 0.6f);
			}
			return field;
		}
	}
}
