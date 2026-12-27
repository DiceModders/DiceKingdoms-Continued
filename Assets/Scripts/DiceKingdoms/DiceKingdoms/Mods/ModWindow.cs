using System;
using System.Collections;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UiButton = UnityEngine.UI.Button;
using UiHorizontalLayout = UnityEngine.UI.HorizontalLayoutGroup;
using UiImage = UnityEngine.UI.Image;
using UiScrollRect = UnityEngine.UI.ScrollRect;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// A built-in mod's own window (as the mods' UiKit windows: ModBridge's group windows, LobbyRules' Game values, Tweaks' Next host), made of the
	/// game's Settings window: its frame (background + ornament), a title in its header style, optional tabs (copies of its tab titles), a
	/// scrolling body that is a copy of its Game panel (so the rows are the Settings window's rows) and its Close button. One window per key;
	/// opening the same key again closes it. It sits next to the Settings window (same canvas, on top) and goes with the scene. It is never higher
	/// than the screen (the canvas is 1920 units wide on every screen, so an ultra-wide one is only about 800 units high): its body scrolls.
	/// The body is rebuilt with <see cref="Rebuild"/> one frame later (never from inside a click of one of its own rows).
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class ModWindow : UIBehaviour
	{
		private const float TitleHeight = 88f, TabsHeight = 72f, FooterHeight = 80f, ScreenMargin = 16f;
		private static readonly Dictionary<string, ModWindow> windows = new Dictionary<string, ModWindow>(StringComparer.Ordinal);

		private readonly List<TabAreaTabTitle> tabs = new List<TabAreaTabTitle>();
		private Action<ModWindow> build;
		private bool rebuildQueued;
		private RectTransform frame;
		private Label title;
		private SettingsTemplates templates;
		private float bodyTop;
		private float height;

		/// <summary>Sizes the window to its rows (between <paramref name="min"/> and <paramref name="max"/> canvas units high).</summary>
		public void FitHeight(float min, float max)
		{
			if (Body == null || frame == null) return;
			UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(Body.Holder);
			float rows = UnityEngine.UI.LayoutUtility.GetPreferredHeight(Body.Holder);
			height = Mathf.Clamp(bodyTop + rows + FooterHeight + 12f, min, max);
			FitScreen();
		}

		private void FitScreen()
		{
			float room = ((RectTransform)transform).rect.height - 2f * ScreenMargin;
			frame.sizeDelta = new Vector2(frame.sizeDelta.x, room > 0f ? Mathf.Min(height, room) : height);
		}

		/// <summary>The screen's size or shape changed.</summary>
		protected override void OnRectTransformDimensionsChange()
		{
			if (frame != null) FitScreen();
		}

		public string Key { get; private set; }

		/// <summary>The body uses the lobby panel's narrow rows (a small window).</summary>
		public bool Narrow { get; private set; }

		/// <summary>The rows' panel (no setting set: rows are added with <see cref="ModRows"/>).</summary>
		public SettingSetInterface Body { get; private set; }

		/// <summary>Unsubscriptions of the current rows; run before every rebuild and when the window goes.</summary>
		public readonly List<Action> Unbind = new List<Action>();

		/// <summary>Raised once when the window goes (closed or its scene unloaded).</summary>
		public event Action Closed;

		public static ModWindow Find(string key) => key != null && windows.TryGetValue(key, out ModWindow w) && w != null ? w : null;

		/// <summary>Closes the window of <paramref name="key"/> when open, else opens it. Returns the opened window (null when it closed or failed).</summary>
		public static ModWindow Toggle(string key, string titleText, Vector2 size, Action<ModWindow> buildRows, SettingSetInterface bodyTemplate = null)
		{
			ModWindow open = Find(key);
			if (open != null)
			{
				open.Close();
				return null;
			}
			return Open(key, titleText, size, buildRows, bodyTemplate: bodyTemplate);
		}

		public static void CloseAll(Func<string, bool> which = null)
		{
			List<ModWindow> list = new List<ModWindow>(windows.Values);
			for (int i = 0; i < list.Count; i++)
				if (list[i] != null && (which == null || which(list[i].Key))) list[i].Close();
		}

		/// <summary>Opens a window (the open one of the same key is closed first); null when the Settings window is not in this scene.</summary>
		/// <param name="bodyTemplate">The panel whose rows the body copies (default: the Settings window's Game panel, 800-unit rows; a small window
		/// passes the lobby settings panel for its narrow rows).</param>
		public static ModWindow Open(string key, string titleText, Vector2 size, Action<ModWindow> buildRows, IReadOnlyList<string> tabNames = null,
			int selectedTab = 0, Action<int> onTab = null, SettingSetInterface bodyTemplate = null)
		{
			Find(key)?.Close();
			SettingsTemplates t = SettingsTemplates.Find();
			if (t == null)
			{
				Debug.LogWarning("[Mods] window '" + key + "': the Settings window (its template) is not in this scene.");
				return null;
			}
			RectTransform root = ModRows.NewRect("Mod Window (" + titleText + ")", t.Parent);
			root.gameObject.SetActive(false); // every copy is made before anything of it wakes up
			root.anchorMin = Vector2.zero;
			root.anchorMax = Vector2.one;
			root.offsetMin = root.offsetMax = Vector2.zero;
			ModWindow window = root.gameObject.AddComponent<ModWindow>();
			window.Key = key;
			window.build = buildRows;
			window.templates = t;
			window.Assemble(titleText, size, tabNames, selectedTab, onTab, bodyTemplate);
			windows[key] = window;
			root.SetAsLastSibling();
			root.gameObject.SetActive(true);
			window.BuildNow();
			return window;
		}

		private void Assemble(string titleText, Vector2 size, IReadOnlyList<string> tabNames, int selectedTab, Action<int> onTab,
			SettingSetInterface bodyTemplate)
		{
			frame = ModRows.NewRect("Frame", transform);
			frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
			frame.sizeDelta = size;
			height = size.y;
			FitScreen();
			if (templates.Background != null) Stretch(Copy(templates.Background, frame));

			title = Instantiate(templates.Game.HeaderPrefab, frame);
			RectTransform tr = (RectTransform)title.transform;
			tr.anchorMin = new Vector2(0f, 1f);
			tr.anchorMax = new Vector2(1f, 1f);
			tr.pivot = new Vector2(0.5f, 1f);
			tr.offsetMin = new Vector2(48f, -TitleHeight + 8f);
			tr.offsetMax = new Vector2(-48f, -8f);
			TextMeshProUGUI tmp = title.GetComponentInChildren<TextMeshProUGUI>(true);
			if (tmp != null)
			{
				tmp.enableAutoSizing = true;
				tmp.fontSizeMin = 16f;
				tmp.fontSizeMax = 36f;
				tmp.alignment = TextAlignmentOptions.Center;
			}
			title.SetText(ModRows.Raw(titleText));

			float top = TitleHeight;
			if (tabNames != null && tabNames.Count > 0 && templates.TabTitle != null)
			{
				RectTransform row = ModRows.NewRect("Tabs", frame);
				row.anchorMin = new Vector2(0f, 1f);
				row.anchorMax = new Vector2(1f, 1f);
				row.pivot = new Vector2(0.5f, 1f);
				row.offsetMin = new Vector2(0f, -top - TabsHeight);
				row.offsetMax = new Vector2(0f, -top);
				UiHorizontalLayout layout = row.gameObject.AddComponent<UiHorizontalLayout>();
				layout.padding = new RectOffset(32, 32, 4, 8);
				layout.spacing = 24f;
				layout.childControlWidth = layout.childControlHeight = true;
				layout.childForceExpandWidth = layout.childForceExpandHeight = true;
				for (int i = 0; i < tabNames.Count; i++) AddTab(row, tabNames[i], i, onTab);
				SelectTab(selectedTab);
				top += TabsHeight;
			}

			bodyTop = top;
			Narrow = bodyTemplate != null;
			float side = Narrow ? 24f : 0f;
			GameObject body = Copy((bodyTemplate != null ? bodyTemplate : templates.Game).gameObject, frame);
			foreach (MonoBehaviour extra in body.GetComponents<MonoBehaviour>())
				if (!(extra is SettingSetInterface)) DestroyImmediate(extra); // the Game panel's own extras (switch rows) stay with it
			body.SetActive(true); // the Game tab's content is inactive while another tab of the Settings window is selected
			Body = body.GetComponent<SettingSetInterface>();
			Body.Clear();
			UiScrollRect scroll = body.GetComponentInChildren<UiScrollRect>(true);
			if (scroll != null && scroll.content != null) scroll.content.anchoredPosition = Vector2.zero; // the template may be scrolled down
			RectTransform br = (RectTransform)body.transform;
			br.anchorMin = Vector2.zero;
			br.anchorMax = Vector2.one;
			br.pivot = new Vector2(0.5f, 0.5f);
			br.offsetMin = new Vector2(side, FooterHeight);
			br.offsetMax = new Vector2(-side, -top);

			if (templates.Close != null)
			{
				GameObject close = Copy(templates.Close.gameObject, frame); // its "Close" text keeps the game's localizer
				UiButton unity = close.GetComponent<UiButton>();
				if (unity != null) unity.onClick = new UiButton.ButtonClickedEvent();
				close.GetComponent<BaseButton>().onClick += Close;
				RectTransform cr = (RectTransform)close.transform;
				cr.anchorMin = cr.anchorMax = new Vector2(1f, 0f);
				cr.pivot = new Vector2(1f, 0f);
				cr.anchoredPosition = new Vector2(-12f, 12f);
			}
		}

		private void AddTab(RectTransform row, string text, int index, Action<int> onTab)
		{
			GameObject copy = Copy(templates.TabTitle.gameObject, row);
			ModRows.StripLocalizers(copy);
			TabAreaTabTitle tab = copy.GetComponent<TabAreaTabTitle>();
			Label label = copy.GetComponentInChildren<Label>(true);
			if (label != null) label.SetText(ModRows.Raw(text));
			UiImage image = copy.GetComponentInChildren<UiImage>(true);
			if (image != null) image.raycastTarget = true;
			UiButton button = copy.AddComponent<UiButton>();
			button.transition = UnityEngine.UI.Selectable.Transition.None;
			button.targetGraphic = image;
			button.onClick.AddListener(() =>
			{
				SelectTab(index);
				onTab?.Invoke(index);
			});
			tabs.Add(tab);
		}

		public void SelectTab(int index)
		{
			for (int i = 0; i < tabs.Count; i++)
				if (tabs[i] != null) tabs[i].Selected = i == index;
		}

		/// <summary>A second footer button (bottom left), e.g. "Reset all values"; the game's close button with another text.</summary>
		public ButtonLabel AddFooterButton(string text, Action onClick)
		{
			if (templates.Close == null) return null;
			GameObject copy = ModRows.CloneInactive(templates.Close.gameObject, out GameObject stash);
			ModRows.StripLocalizers(copy);
			UiButton unity = copy.GetComponent<UiButton>();
			if (unity != null) unity.onClick = new UiButton.ButtonClickedEvent();
			ButtonLabel button = copy.GetComponent<ButtonLabel>();
			if (button != null && onClick != null) button.onClick += onClick;
			RectTransform r = (RectTransform)copy.transform;
			r.SetParent(frame, false);
			DestroyImmediate(stash);
			r.anchorMin = r.anchorMax = Vector2.zero;
			r.pivot = Vector2.zero;
			r.anchoredPosition = new Vector2(12f, 12f);
			r.sizeDelta = new Vector2(160f, r.sizeDelta.y);
			ModRows.SetButtonText(button, text, 20f);
			return button;
		}

		/// <summary>Builds the rows again on the next frame (scroll position kept).</summary>
		public void Rebuild()
		{
			if (rebuildQueued || !isActiveAndEnabled) return;
			rebuildQueued = true;
			StartCoroutine(RebuildNextFrame());
		}

		private IEnumerator RebuildNextFrame()
		{
			yield return null;
			rebuildQueued = false;
			UiScrollRect scroll = Body != null ? Body.GetComponentInChildren<UiScrollRect>(true) : null;
			Vector2 at = scroll != null && scroll.content != null ? scroll.content.anchoredPosition : Vector2.zero;
			BuildNow();
			if (scroll != null && scroll.content != null)
			{
				Canvas.ForceUpdateCanvases();
				scroll.content.anchoredPosition = at;
			}
		}

		/// <summary>Builds the rows now (the harness and the first build).</summary>
		public void BuildNow()
		{
			RunUnbind();
			if (Body == null) return;
			Body.Clear();
			try { build?.Invoke(this); }
			catch (Exception e) { Debug.LogError("[Mods] window '" + Key + "': " + e); }
		}

		public void Close()
		{
			if (this != null && gameObject != null) Destroy(gameObject);
		}

		protected override void OnDestroy()
		{
			RunUnbind();
			if (Key != null && windows.TryGetValue(Key, out ModWindow w) && w == this) windows.Remove(Key);
			Action closed = Closed;
			Closed = null;
			closed?.Invoke();
		}

		private void RunUnbind()
		{
			for (int i = 0; i < Unbind.Count; i++)
			{
				try { Unbind[i](); }
				catch (Exception e) { Debug.LogException(e); }
			}
			Unbind.Clear();
		}

		private static GameObject Copy(GameObject template, Transform parent)
		{
			GameObject copy = Instantiate(template, parent);
			copy.SetActive(true);
			return copy;
		}

		private static void Stretch(GameObject go)
		{
			RectTransform r = (RectTransform)go.transform;
			r.anchorMin = Vector2.zero;
			r.anchorMax = Vector2.one;
			r.pivot = new Vector2(0.5f, 0.5f);
			r.offsetMin = r.offsetMax = Vector2.zero;
		}

		/// <summary>The parts of the game's Settings window the windows are made of.</summary>
		private sealed class SettingsTemplates
		{
			public Transform Parent;
			public SettingSetInterface Game;
			public GameObject Background;
			public TabAreaTabTitle TabTitle;
			public BaseButton Close;

			public static SettingsTemplates Find()
			{
				SettingSetsInterface settings = FindFirstObjectByType<SettingSetsInterface>(FindObjectsInactive.Include);
				if (settings == null || settings.GamePanel == null) return null;
				SettingsTemplates t = new SettingsTemplates
				{
					Parent = settings.transform.parent != null ? settings.transform.parent : settings.transform,
					Game = settings.GamePanel,
					Close = settings.CloseButton
				};
				TabArea area = settings.GetComponentInChildren<TabArea>(true);
				if (area != null)
				{
					t.TabTitle = area.GetComponentInChildren<TabAreaTabTitle>(true);
					Transform background = area.transform.Find("Background");
					if (background != null) t.Background = background.gameObject;
				}
				return t;
			}
		}
	}
}
