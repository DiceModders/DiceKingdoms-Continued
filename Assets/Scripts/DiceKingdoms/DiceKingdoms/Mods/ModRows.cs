using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using TMPro;
using UnityEngine;
using GameToggle = DiceKingdoms.Interface.Toggle;
using ITextElement = DiceKingdoms.Interface.ITextElement;
using UiButton = UnityEngine.UI.Button;
using UiGraphic = UnityEngine.UI.Graphic;
using UiLayoutElement = UnityEngine.UI.LayoutElement;

namespace DiceKingdoms.Mods
{
	/// <summary>One row made for a lobby rule: the row object, its widget and the rule's description line (may be null).</summary>
	public sealed class ModRow
	{
		public ILobbyRule Rule;
		public GameObject Root;
		public AbstractSettingInterface Widget;
		public Label Info;
		/// <summary>The text <see cref="Info"/> shows now (the description, or the reason the rule is locked).</summary>
		public string ShownInfo;
	}

	/// <summary>One line of the lobby list: its row, its on/off tick and its [Open] button (null when it has none).</summary>
	public readonly struct FeatureLine
	{
		public readonly GameObject Root;
		public readonly GameToggle Tick;
		public readonly ButtonLabel Open;

		public FeatureLine(GameObject root, GameToggle tick, ButtonLabel open)
		{
			Root = root;
			Tick = tick;
			Open = open;
		}
	}

	/// <summary>
	/// The rows of the built-in mods, made of the game's own setting-panel parts (the panel's entry / header prefabs and its widget prefabs:
	/// bool -> tick, float -> slider, an enum drop-down without its enum, the small button of the lobby-code widget):
	/// <list type="bullet">
	/// <item>the lobby list's lines (<see cref="Feature"/>), laid out for the lobby settings box (430 canvas units wide);</item>
	/// <item>the windows' setting rows with the game's label column (<see cref="Rule"/>, <see cref="Slider"/>, <see cref="DropdownRow"/>);</item>
	/// <item>the windows' free rows: <see cref="Row"/> with its parts put in place by <see cref="Place"/>.</item>
	/// </list>
	/// </summary>
	public static class ModRows
	{
		public static readonly Color Dim = new Color(0.80f, 0.76f, 0.70f, 1f);
		public static readonly Color Gold = new Color(1f, 0.82f, 0.45f, 1f);
		public static readonly Color WarningColor = new Color(1f, 0.55f, 0.4f, 1f);

		/// <summary>The game's button art has 16-unit borders: from 32 units up its stretched middle shows as notches and hairlines in a small button.</summary>
		public const float ControlHeight = 31.75f;

		/// <summary>The left and right margin of a window's rows.</summary>
		public const float Side = 56f;

		// a line of the lobby list, in the width of the lobby settings box (430):
		// |  50 free  |  name, right-aligned  | 15 |  tick 20  | 15 |  button 112  |  28 free (scroll bar)  |
		// the strip on the left keeps the names clear of the gear button over the box's top left corner
		private const float LineWidth = 430f, LineHeight = 40f, LineLeft = 50f, LineGap = 15f, LineTick = 175f, TickSize = 20f, LineButton = 140f, LineRight = 28f;
		private const float StepWidth = 40f, StepGap = 6f, TipWidth = 440f;

		public static StructuredText Raw(string text) => new StructuredText(new ITextElement[] { new ITextElement.Raw { value = text ?? string.Empty } });

		/// <summary>
		/// A row for a Toggle / Number / Choice rule (text rules: null), with its description line when it has one. It follows the rule's Changed
		/// event; <paramref name="unbind"/> collects the unsubscriptions.
		/// </summary>
		public static ModRow Rule(SettingSetInterface panel, ILobbyRule rule, string title, List<Action> unbind)
		{
			AbstractSettingInterface widget = rule.Kind switch
			{
				LobbyRuleKind.Toggle => Toggle(panel, title, (LobbyRule<bool>)rule, unbind),
				LobbyRuleKind.Number => Number(panel, title, (LobbyRule<int>)rule, unbind),
				LobbyRuleKind.Choice => Choice(panel, title, (LobbyRule<int>)rule, unbind),
				_ => null
			};
			if (widget == null) return null;
			string locked = rule.Lockable ? rule.LockedBy : null;
			widget.Interactable = rule.Editable && locked == null;
			ModRow row = new ModRow { Rule = rule, Widget = widget, Root = EntryOf(widget) };
			if (!string.IsNullOrWhiteSpace(rule.Description) || rule.Lockable)
			{
				row.Info = Info(panel, locked ?? rule.Description ?? string.Empty, false, locked != null ? WarningColor : (Color?)null);
				row.ShownInfo = locked ?? rule.Description ?? string.Empty;
			}
			return row;
		}

		/// <summary>
		/// Shows / hides the rows by their rules' Visible and lets only who may edit change them; a locked rule (Building limits of a building
		/// Technology limits owns) is not editable and its line says why.
		/// </summary>
		public static void Refresh(List<ModRow> rows)
		{
			for (int i = 0; i < rows.Count; i++)
			{
				ModRow r = rows[i];
				if (r.Root == null) continue;
				bool visible = r.Rule.Visible;
				string locked = r.Rule.Lockable ? r.Rule.LockedBy : null;
				if (r.Root.activeSelf != visible) r.Root.SetActive(visible);
				if (r.Info != null)
				{
					string text = locked ?? r.Rule.Description ?? string.Empty;
					if (!string.Equals(text, r.ShownInfo, StringComparison.Ordinal))
					{
						r.ShownInfo = text;
						r.Info.SetText(Raw(text));
						r.Info.Color = locked != null ? WarningColor : Dim;
					}
					bool infoShown = visible && text.Length > 0;
					if (r.Info.gameObject.activeSelf != infoShown) r.Info.gameObject.SetActive(infoShown);
				}
				if (r.Widget != null) r.Widget.Interactable = r.Rule.Editable && locked == null;
			}
		}

		private static GameObject EntryOf(Component widget)
		{
			SettingEntryInterface entry = widget.GetComponentInParent<SettingEntryInterface>(true);
			return entry != null ? entry.gameObject : widget.gameObject;
		}

		// ------------------------------------------------------------------ rule widgets

		public static AbstractSettingInterface Toggle(SettingSetInterface panel, string title, LobbyRule<bool> rule, List<Action> unbind)
		{
			if (!panel.TryGetPrefab(typeof(bool), out AbstractSettingInterface prefab)) return null;
			SettingSet.Setting<bool> proxy = new SettingSet.Setting<bool>();
			proxy.Value = rule.Value;
			AbstractSettingInterface widget = Entry(panel, title).InstantiateContent(prefab);
			widget.BindSetting(proxy);
			bool syncing = false;
			proxy.OnValueChanged += v =>
			{
				if (syncing) return;
				if (!rule.TrySet(v)) Sync(ref syncing, proxy, rule.Value); // refused: back to the host's value
			};
			Action<bool> fromRule = v => Sync(ref syncing, proxy, v);
			rule.Changed += fromRule;
			unbind.Add(() => rule.Changed -= fromRule);
			return widget;
		}

		public static AbstractSettingInterface Number(SettingSetInterface panel, string title, LobbyRule<int> rule, List<Action> unbind)
		{
			AbstractSettingInterface widget = Slider(panel, title, rule.Min, rule.Max, rule.Step, () => rule.Value, rule.TrySet, out Action refresh);
			if (widget == null) return null;
			Action<int> fromRule = _ => refresh();
			rule.Changed += fromRule;
			unbind.Add(() => rule.Changed -= fromRule);
			return widget;
		}

		/// <summary>
		/// A slider row for an integer, snapped to <paramref name="step"/> counted from <paramref name="min"/> (49, 51, 53 ... for a step of 2, as
		/// ModBridge); a refused value springs back. <paramref name="refresh"/> puts the slider back on <paramref name="get"/>.
		/// </summary>
		public static AbstractSettingInterface Slider(SettingSetInterface panel, string title, int min, int max, int step, Func<int> get,
			Func<int, bool> set, out Action refresh)
		{
			refresh = null;
			if (!panel.TryGetPrefab(typeof(float), out AbstractSettingInterface prefab)) return null;
			SettingSet.Setting<float> proxy = new SettingSet.Setting<float> { Range = new SettingSet.Range<float>(min, max) };
			proxy.Value = get();
			AbstractSettingInterface widget = Entry(panel, title).InstantiateContent(prefab);
			widget.BindSetting(proxy);
			bool syncing = false;
			int lo = min, hi = max, s = Math.Max(1, step);
			proxy.OnValueChanged += v =>
			{
				if (syncing) return;
				int snapped = Math.Clamp(lo + (int)Math.Round((v - lo) / s, MidpointRounding.AwayFromZero) * s, lo, hi);
				if (!set(snapped)) snapped = get();
				if (!Mathf.Approximately(v, snapped)) Sync(ref syncing, proxy, (float)snapped);
			};
			refresh = () => Sync(ref syncing, proxy, (float)get());
			return widget;
		}

		public static AbstractSettingInterface Choice(SettingSetInterface panel, string title, LobbyRule<int> rule, List<Action> unbind)
		{
			IReadOnlyList<string> names = rule.Choices;
			if (names == null) return null;
			Dropdown dropdown = DropdownRow(panel, title, out RuleChoiceWidget widget);
			if (dropdown == null) return null;
			List<(StructuredText label, object value)> entries = new List<(StructuredText, object)>(names.Count);
			for (int i = 0; i < names.Count; i++) entries.Add((Raw(names[i]), i));
			dropdown.SetEntries(entries);
			dropdown.SelectedValue = rule.Value;
			bool syncing = false;
			dropdown.onSelect = selected =>
			{
				if (syncing || !(selected is int index)) return;
				if (!rule.TrySet(index))
				{
					syncing = true;
					dropdown.SelectedValue = rule.Value;
					syncing = false;
				}
			};
			Action<int> fromRule = v =>
			{
				syncing = true;
				dropdown.SelectedValue = v;
				syncing = false;
			};
			rule.Changed += fromRule;
			unbind.Add(() => rule.Changed -= fromRule);
			return widget;
		}

		/// <summary>A row with a copy of the game's drop-down widget without its enum binding.</summary>
		public static Dropdown DropdownRow(SettingSetInterface panel, string title, out RuleChoiceWidget widget)
		{
			widget = null;
			AbstractSettingInterface prefab = panel.FindEnumDropdownPrefab();
			if (prefab == null) return null;
			SettingEntryInterface entry = Entry(panel, title);
			GameObject copy = CloneInactive(prefab.gameObject, out GameObject stash);
			Dropdown dropdown = copy.GetComponentInChildren<Dropdown>(true);
			AbstractSettingInterface original = copy.GetComponent<AbstractSettingInterface>();
			if (original != null) UnityEngine.Object.DestroyImmediate(original);
			widget = copy.AddComponent<RuleChoiceWidget>();
			widget.Init(dropdown);
			Place(dropdown, 0f, 0f, 0f, 200f);
			copy.transform.SetParent(entry.ContentHolder, false);
			UnityEngine.Object.DestroyImmediate(stash);
			return dropdown;
		}

		// ------------------------------------------------------------------ text and buttons

		/// <summary>A small text line (a rule's description, a status or a warning) in the panel's header style, smaller, left aligned, wrapped.</summary>
		public static Label Info(SettingSetInterface panel, string text, bool narrow, Color? color = null)
		{
			Label line = panel.AddHeader(Raw(text));
			TextMeshProUGUI tmp = line.GetComponentInChildren<TextMeshProUGUI>(true);
			if (tmp != null)
			{
				tmp.enableAutoSizing = false;
				tmp.fontSize = narrow ? 14f : 18f;
				tmp.alignment = TextAlignmentOptions.Left;
				tmp.textWrappingMode = TextWrappingModes.Normal;
				tmp.margin = narrow ? new Vector4(12f, 0f, 16f, 6f) : new Vector4(56f, 0f, 56f, 8f);
			}
			line.Color = color ?? Dim;
			return line;
		}

		/// <summary>A heading line (the panel's own header prefab) in another size and colour, <paramref name="top"/> units below the row before it.</summary>
		public static Label Heading(SettingSetInterface panel, string text, float size, Color color, float top = 0f)
		{
			Label header = panel.AddHeader(Raw(text));
			header.Color = color;
			TextMeshProUGUI tmp = header.GetComponentInChildren<TextMeshProUGUI>(true);
			if (tmp != null)
			{
				tmp.enableAutoSizing = false;
				tmp.fontSize = size;
				tmp.margin = new Vector4(0f, top, 0f, 0f);
			}
			return header;
		}

		/// <summary>"title   [text]": a row whose widget is one of the game's small buttons (left in the widget area, like the drop-downs).</summary>
		public static ButtonLabel ButtonRow(SettingSetInterface panel, string title, string text, Action onClick)
		{
			ButtonLabel template = ButtonTemplate(panel);
			if (template == null) return null;
			ButtonLabel button = NewButton(template, WidgetArea(Entry(panel, title)), text, onClick);
			Place(button, 0f, 0f, 0f, 112f);
			return button;
		}

		/// <summary>A full-width button row (a section heading that opens / closes its section).</summary>
		public static ButtonLabel Bar(SettingSetInterface panel, string text, Action onClick)
		{
			ButtonLabel template = ButtonTemplate(panel);
			if (template == null) return null;
			ButtonLabel button = NewButton(template, Row(panel, "bar", 40f), text, onClick);
			Place(button, 0f, 1f, Side, -Side);
			SetButtonText(button, text, 18f);
			return button;
		}

		/// <summary>A centred button (the Upkeep offering), <paramref name="width"/> canvas units wide.</summary>
		public static ButtonLabel CenterButton(SettingSetInterface panel, string text, Action onClick, float width)
		{
			ButtonLabel template = ButtonTemplate(panel);
			if (template == null) return null;
			ButtonLabel button = NewButton(template, Row(panel, "button", 42f), text, onClick);
			Place(button, 0.5f, 0.5f, -width * 0.5f, width * 0.5f);
			SetButtonText(button, text, 18f);
			return button;
		}

		/// <summary>A thin line between two parts of a window.</summary>
		public static void Separator(SettingSetInterface panel, bool narrow)
		{
			RectTransform line = NewRect("line", Row(panel, "separator", 14f));
			float side = narrow ? 12f : Side;
			Place(line, 0f, 1f, side, -side, 2f);
			UnityEngine.UI.Image image = line.gameObject.AddComponent<UnityEngine.UI.Image>();
			image.color = new Color(Dim.r, Dim.g, Dim.b, 0.35f);
			image.raycastTarget = false;
		}

		// ------------------------------------------------------------------ the lobby list

		/// <summary>
		/// "name   [tick]   [Open]": one compact line for a whole feature. The columns are fixed from the row's right edge, so the ticks and the
		/// buttons of all lines stand in one column each; the description is the line's tooltip.
		/// </summary>
		public static FeatureLine Feature(SettingSetInterface panel, string title, string tip, bool hasTick, string openText, Action open)
		{
			RectTransform row = Row(panel, "feature", LineHeight);
			Label name = Text(panel, row, title, TextAlignmentOptions.Right);
			Place(name, 0f, 1f, LineLeft, -(LineTick + LineGap), LineHeight);
			FitLine(name, title, LineWidth - LineLeft - LineTick - LineGap);
			GameToggle tick = hasTick ? NewToggle(panel, row) : null;
			if (tick != null) Place(tick, 1f, 1f, -LineTick, -LineTick + TickSize, TickSize);
			ButtonLabel template = open != null ? ButtonTemplate(panel) : null;
			ButtonLabel button = template != null ? NewButton(template, row, openText, open) : null;
			if (button != null) Place(button, 1f, 1f, -LineButton, -LineRight);
			Tip(row.gameObject, tip);
			return new FeatureLine(row.gameObject, tick, button);
		}

		// ------------------------------------------------------------------ free rows and their parts

		/// <summary>An empty row over the panel's whole width; its parts are put in place with <see cref="Place"/>.</summary>
		public static RectTransform Row(SettingSetInterface panel, string name, float height)
		{
			RectTransform row = NewRect(name, panel.Holder);
			UiLayoutElement layout = row.gameObject.AddComponent<UiLayoutElement>();
			layout.minHeight = layout.preferredHeight = height;
			return row;
		}

		/// <summary>
		/// Puts a part into its row, vertically centred: from <paramref name="left"/> units beside the row's point <paramref name="from"/> (0 = left
		/// edge, 1 = right edge) to <paramref name="right"/> units beside <paramref name="to"/>.
		/// </summary>
		public static void Place(Component part, float from, float to, float left, float right, float height = ControlHeight)
		{
			RectTransform r = (RectTransform)part.transform;
			r.anchorMin = new Vector2(from, 0.5f);
			r.anchorMax = new Vector2(to, 0.5f);
			r.pivot = new Vector2(0.5f, 0.5f);
			r.offsetMin = new Vector2(left, -height * 0.5f);
			r.offsetMax = new Vector2(right, height * 0.5f);
		}

		/// <summary>A text on one line in a free row, in the panel's own font (shrinks a little when its place is too narrow).</summary>
		public static Label Text(SettingSetInterface panel, RectTransform row, string text, TextAlignmentOptions alignment, float size = 18f)
		{
			Label label = UnityEngine.Object.Instantiate(panel.HeaderPrefab, row);
			label.SetText(Raw(text));
			TextMeshProUGUI tmp = label.GetComponentInChildren<TextMeshProUGUI>(true);
			if (tmp != null)
			{
				tmp.alignment = alignment;
				tmp.textWrappingMode = TextWrappingModes.NoWrap;
				tmp.enableAutoSizing = true;
				tmp.fontSizeMin = 12f;
				tmp.fontSizeMax = size;
			}
			return label;
		}

		/// <summary>One line down to 14 units; a name that is too long even then goes onto two lines.</summary>
		private static void FitLine(Label label, string text, float width)
		{
			TextMeshProUGUI tmp = label.GetComponentInChildren<TextMeshProUGUI>(true);
			if (tmp == null) return;
			tmp.fontSizeMin = 14f;
			tmp.enableAutoSizing = false;
			tmp.fontSize = 14f;
			bool fits = tmp.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x <= width;
			tmp.enableAutoSizing = true;
			if (fits) return;
			tmp.textWrappingMode = TextWrappingModes.Normal;
			tmp.fontSizeMin = 11f;
			tmp.fontSizeMax = 14f;
		}

		/// <summary>The game's tick box alone (the panel's bool widget without its text and its setting).</summary>
		public static GameToggle NewToggle(SettingSetInterface panel, Transform parent)
		{
			if (!panel.TryGetPrefab(typeof(bool), out AbstractSettingInterface prefab)) return null;
			GameObject copy = CloneInactive(prefab.GetComponentInChildren<GameToggle>(true).gameObject, out GameObject stash);
			GameToggle toggle = copy.GetComponent<GameToggle>();
			if (toggle.Label != null) toggle.Label.gameObject.SetActive(false);
			copy.transform.SetParent(parent, false);
			UnityEngine.Object.DestroyImmediate(stash);
			return toggle;
		}

		/// <summary>"[x] text" in a part of a free row (see <see cref="Place"/>), with the text's description as its tooltip.</summary>
		public static GameToggle Tick(SettingSetInterface panel, RectTransform row, string text, string tip, float from, float to, float left, float right,
			Action<bool> changed)
		{
			RectTransform part = NewRect("tick", row);
			Place(part, from, to, left, right, row.GetComponent<UiLayoutElement>().preferredHeight);
			GameToggle toggle = NewToggle(panel, part);
			if (toggle == null) return null;
			Place(toggle, 0f, 0f, 0f, TickSize, TickSize);
			toggle.onChange += changed;
			Place(Text(panel, part, text, TextAlignmentOptions.Left), 0f, 1f, TickSize + LineGap, 0f, 24f);
			Tip(part.gameObject, tip);
			return toggle;
		}

		/// <summary>One of the game's drop-downs over a list of names; <paramref name="picked"/> gets the picked index.</summary>
		public static Dropdown NewDropdown(SettingSetInterface panel, Transform parent, IReadOnlyList<string> names, int selected, Action<int> picked)
		{
			AbstractSettingInterface prefab = panel.FindEnumDropdownPrefab();
			if (prefab == null) return null;
			GameObject copy = CloneInactive(prefab.GetComponentInChildren<Dropdown>(true).gameObject, out GameObject stash);
			Dropdown dropdown = copy.GetComponent<Dropdown>();
			List<(StructuredText label, object value)> entries = new List<(StructuredText, object)>(names.Count);
			for (int i = 0; i < names.Count; i++) entries.Add((Raw(names[i]), i));
			dropdown.SetEntries(entries);
			if (names.Count > 0) dropdown.SelectedValue = selected;
			dropdown.onSelect = v => picked((int)v);
			copy.transform.SetParent(parent, false);
			UnityEngine.Object.DestroyImmediate(stash);
			return dropdown;
		}

		/// <summary>The width of a <see cref="Stepper"/> whose value has <paramref name="valueWidth"/> units.</summary>
		public static float StepperWidth(float valueWidth) => 2f * (StepWidth + StepGap) + valueWidth;

		/// <summary>
		/// "[-] value [+]", from <paramref name="left"/> units beside the row's point <paramref name="at"/> (0 = left edge, 1 = right edge);
		/// <paramref name="step"/> gets -1 or +1.
		/// </summary>
		public static (ButtonLabel minus, Label value, ButtonLabel plus) Stepper(SettingSetInterface panel, ButtonLabel template, RectTransform row, float at,
			float left, float valueWidth, Action<int> step)
		{
			ButtonLabel minus = NewButton(template, row, "-", () => step(-1));
			Place(minus, at, at, left, left + StepWidth);
			left += StepWidth + StepGap;
			Label value = Text(panel, row, string.Empty, TextAlignmentOptions.Center);
			Place(value, at, at, left, left + valueWidth);
			left += valueWidth + StepGap;
			ButtonLabel plus = NewButton(template, row, "+", () => step(1));
			Place(plus, at, at, left, left + StepWidth);
			return (minus, value, plus);
		}

		/// <summary>
		/// The game's tooltip for a row or a part of one: shown while the pointer rests anywhere on it, long texts wrapped. Nothing for an empty text.
		/// </summary>
		public static void Tip(GameObject part, string text)
		{
			if (string.IsNullOrWhiteSpace(text)) return;
			CatchPointer(part);
			HasToolTip tip = part.AddComponent<HasToolTip>();
			tip.text = Raw(text);
			tip.maxWidth = TipWidth;
		}

		/// <summary>The game's small text button (the lobby-code widget's "Copy" button) from the panel's widget prefabs.</summary>
		public static ButtonLabel ButtonTemplate(SettingSetInterface panel)
		{
			foreach (AbstractSettingInterface prefab in panel.Prefabs)
			{
				if (prefab == null) continue;
				ButtonLabel button = prefab.GetComponentInChildren<ButtonLabel>(true);
				if (button != null) return button;
			}
			return null;
		}

		/// <summary>A copy of a game button with its own text and click (no click of the template comes along).</summary>
		public static ButtonLabel NewButton(ButtonLabel template, Transform parent, string text, Action onClick)
		{
			GameObject copy = CloneInactive(template.gameObject, out GameObject stash);
			StripLocalizers(copy);
			UiButton unity = copy.GetComponent<UiButton>();
			if (unity != null) unity.onClick = new UiButton.ButtonClickedEvent();
			ButtonLabel button = copy.GetComponent<ButtonLabel>();
			if (onClick != null) button.onClick += onClick;
			copy.transform.SetParent(parent, false);
			UnityEngine.Object.DestroyImmediate(stash);
			SetButtonText(button, text, 0f);
			return button;
		}

		public static void SetButtonText(ButtonLabel button, string text, float size)
		{
			if (button == null || button.label == null) return;
			button.label.SetText(Raw(text));
			if (size > 0f)
			{
				TextMeshProUGUI tmp = button.label.GetComponentInChildren<TextMeshProUGUI>(true);
				if (tmp != null)
				{
					tmp.enableAutoSizing = true;
					tmp.fontSizeMin = 10f;
					tmp.fontSizeMax = size;
				}
			}
		}

		/// <summary>
		/// A tick row laid out "[x] title" over the row's whole width (the entry's widget column shrinks to the tick and goes first), so a long
		/// title stays on one line instead of wrapping in the narrow label column left of the tick.
		/// </summary>
		public static void TickFirst(AbstractSettingInterface widget)
		{
			if (widget == null) return;
			SettingEntryInterface entry = widget.GetComponentInParent<SettingEntryInterface>(true);
			if (entry == null) return;
			const float tick = 36f;
			RectTransform content = entry.ContentHolder;
			Transform rowRoot = content.parent;
			UnityEngine.UI.HorizontalLayoutGroup row = rowRoot != null ? rowRoot.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>() : null;
			if (row != null)
			{
				row.childForceExpandWidth = false;
				row.spacing = 6f;
				row.padding = new RectOffset(row.padding.left + 6, row.padding.right + 6, row.padding.top, row.padding.bottom);
			}
			content.SetAsFirstSibling();
			UiLayoutElement c = content.GetComponent<UiLayoutElement>();
			if (c == null) c = content.gameObject.AddComponent<UiLayoutElement>();
			c.minWidth = c.preferredWidth = tick;
			c.flexibleWidth = 0f;
			RectTransform w = (RectTransform)widget.transform;
			w.anchorMin = Vector2.zero;
			w.anchorMax = Vector2.one;
			w.pivot = new Vector2(0.5f, 0.5f);
			w.offsetMin = w.offsetMax = Vector2.zero;
			DiceKingdoms.Interface.Toggle toggle = widget.GetComponentInChildren<DiceKingdoms.Interface.Toggle>(true);
			if (toggle != null)
			{
				UnityEngine.UI.Toggle unityToggle = toggle.GetComponentInChildren<UnityEngine.UI.Toggle>(true);
				if (unityToggle != null && unityToggle.transform != widget.transform)
				{
					RectTransform t = (RectTransform)unityToggle.transform;
					t.sizeDelta = new Vector2(tick, t.sizeDelta.y);
				}
				if (toggle.Label != null && !toggle.transform.IsChildOf(toggle.Label.transform)) toggle.Label.gameObject.SetActive(false); // the toggle's own text column would cover the title
			}
			foreach (TextMeshProUGUI text in entry.GetComponentsInChildren<TextMeshProUGUI>(true))
			{
				if (text.transform.IsChildOf(content)) continue;
				text.alignment = TextAlignmentOptions.MidlineLeft;
				UiLayoutElement l = text.GetComponentInParent<UiLayoutElement>(true);
				if (l != null && l.transform != content && l.transform.parent == rowRoot)
				{
					l.minWidth = 0f;
					l.flexibleWidth = 1f;
				}
			}
		}

		/// <summary>
		/// Every scroll view of a loaded scene (all are windows or panels; the mods' windows are copies of them), see <see cref="CatchScroll"/>.
		/// </summary>
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void CatchScrollInScenes() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) =>
		{
			foreach (GameObject root in scene.GetRootGameObjects()) CatchScroll(root);
		};

		/// <summary>
		/// Lets the mouse wheel scroll the panel anywhere over it: a scroll view only gets the wheel through something its pointer is over, and the
		/// rows' gaps and texts are no raycast targets, so the viewport gets a see-through raycast target (its own graphic when it has one).
		/// </summary>
		private static void CatchScroll(GameObject panel)
		{
			foreach (UnityEngine.UI.ScrollRect scroll in panel.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true))
			{
				CatchPointer(scroll.viewport != null ? scroll.viewport.gameObject : scroll.gameObject);
			}
		}

		/// <summary>The pointer finds the object over its whole area: its own graphic becomes a raycast target, else it gets a see-through one.</summary>
		private static void CatchPointer(GameObject target)
		{
			if (!target.TryGetComponent(out UiGraphic graphic))
			{
				graphic = target.AddComponent<UnityEngine.UI.Image>();
				graphic.color = Color.clear;
			}
			graphic.raycastTarget = true;
		}

		// ------------------------------------------------------------------ helpers

		/// <summary>The widget area of a row (as wide and high as the game's widgets; the entry's layout stretches it to the row's widget column).</summary>
		public static RectTransform WidgetArea(SettingEntryInterface entry)
		{
			RectTransform area = NewRect("widget", entry.ContentHolder);
			area.sizeDelta = new Vector2(400f, 48f);
			return area;
		}

		/// <summary>
		/// A row of the panel with its title; a long title wraps onto two lines instead of shrinking to an unreadable size in a narrow label column
		/// (the entry's own auto-size stays, from a readable minimum).
		/// </summary>
		public static SettingEntryInterface Entry(SettingSetInterface panel, string title)
		{
			SettingEntryInterface entry = panel.AddEntry(Raw(title));
			foreach (TextMeshProUGUI text in entry.GetComponentsInChildren<TextMeshProUGUI>(true))
			{
				if (text.transform.IsChildOf(entry.ContentHolder)) continue;
				text.textWrappingMode = TextWrappingModes.Normal;
				text.fontSizeMin = Mathf.Min(text.fontSizeMax, 11f);
				text.fontSizeMax = Mathf.Min(text.fontSizeMax, 18f);
			}
			return entry;
		}

		/// <summary>An instance of <paramref name="template"/> under an inactive holder (no Awake until it is moved out); destroy the holder after.</summary>
		public static GameObject CloneInactive(GameObject template, out GameObject stash)
		{
			stash = new GameObject("mods-stash");
			stash.SetActive(false);
			return UnityEngine.Object.Instantiate(template, stash.transform);
		}

		/// <summary>Removes the localizers of a copied text (they would put the template's own text back).</summary>
		public static void StripLocalizers(GameObject copy)
		{
			foreach (UnityEngine.Localization.PropertyVariants.GameObjectLocalizer l in copy.GetComponentsInChildren<UnityEngine.Localization.PropertyVariants.GameObjectLocalizer>(true))
				UnityEngine.Object.DestroyImmediate(l);
		}

		public static RectTransform NewRect(string name, Transform parent)
		{
			GameObject go = new GameObject(name, typeof(RectTransform));
			go.layer = parent != null ? parent.gameObject.layer : 5;
			RectTransform rect = (RectTransform)go.transform;
			rect.SetParent(parent, false);
			return rect;
		}

		private static void Sync<T>(ref bool syncing, SettingSet.Setting<T> proxy, T value)
		{
			syncing = true;
			try { proxy.Value = value; }
			finally { syncing = false; }
		}
	}
}
