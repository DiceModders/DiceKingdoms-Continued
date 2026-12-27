using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using InputSettings = DiceKingdoms.Meta.InputSettings;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Tweaks 1.0.1, the local quality-of-life parts (DiceKingdoms-Tweaks\src ChatLog.cs, History.cs, HistoryWindow.cs, BuildHotkeys.cs,
	/// GameSettings.cs, Options.cs). Nothing here is sent to anybody or changes the simulation:
	/// <list type="bullet">
	/// <item>Chat / event log: how many lines stay on screen and how many seconds a line stays (0 = the game's own value), read by ChatInterface /
	/// LogInterface when they add a line (the mod set the same two fields: maximumMessages and the line prefab's displayDuration).</item>
	/// <item>History: every chat line and event of the match (the game shows only the last few), in a window from the top bar (the mod's
	/// "research" icon, order 20) or the Settings row; Save writes it to a text file.</item>
	/// <item>Build keys (default Q / X, changeable in Settings): the pickaxe tool exactly as its button, and burning your own building under the
	/// mouse with the game's own burn action (the Castle only when allowed). Polled only while the build interface is shown.</item>
	/// <item>Settings > Game: "Interface tweaks" (the four numbers, History [Open], the keys, the Castle tick).</item>
	/// </list>
	/// The feature switch (Tweaks) turns all of it off: the game's own numbers, no history, no keys.
	/// </summary>
	public static class TweaksQol
	{
		private static bool installed;
		private static ModIdentity Mod => BuiltInMods.Tweaks;

		internal static string T(string key, params object[] values) => BuiltInTexts.T(Mod, key, values);

		private static ModSettings Settings => SettingSets.Instance != null ? SettingSets.Instance.modSettings : null;

		private static bool On => ModFeatures.Tweaks.IsOn;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			// texts of the rebuild's own Castle tick (the mod had it only as a config entry, without a translated title)
			TextSet own = ModTexts.Of(Mod);
			if (own != null)
				own.Merge(TextSet.Parse(@"{
  ""settings.burnCastle"": { ""en"": ""The burn key may burn your Castle"", ""de"": ""Die Brenn-Taste darf deine Burg anzünden"", ""fr"": ""La touche de feu peut brûler votre château"", ""ru"": ""Клавиша поджога может сжечь ваш замок"", ""uk"": ""Клавіша підпалу може спалити ваш замок"", ""zh-CN"": ""烧毁键可以烧毁你的城堡"" },
  ""settings.keysInfo"": { ""en"": ""Build phase keys: burning the Castle burns every other building, and with no Castle left you lose."", ""de"": ""Tasten der Bauphase: brennt die Burg, brennen alle anderen Gebäude, und ohne Burg verlierst du."", ""fr"": ""Touches de la phase de construction : brûler le château brûle tous les autres bâtiments, et sans château vous perdez."", ""ru"": ""Клавиши фазы строительства: если сжечь замок, сгорят все остальные здания, а без замка вы проиграете."", ""uk"": ""Клавіші фази будівництва: якщо спалити замок, згорять усі інші будівлі, а без замку ви програєте."", ""zh-CN"": ""建造阶段按键：烧毁城堡会烧毁其他所有建筑，没有城堡你就输了。"" }
}", null, Mod.Name + " (rebuild)"));
			BuildInterface.ShownChanged += Keys.Follow;
			ModFeatures.Tweaks.Changed += _ =>
			{
				Keys.Follow();
				ModEvents.Raise(HistoryChanged, "history");
			};
		}

		// ------------------------------------------------------------------ chat / event log (ChatLog.cs)

		/// <summary>Lines on screen: the player's number (1..20) while Tweaks is on, else the game's.</summary>
		public static int Lines(bool chat, int game)
		{
			ModSettings s = Settings;
			if (!On || s == null) return game;
			int v = chat ? s.tweaksChatLines.Value : s.tweaksEventLines.Value;
			return v > 0 ? Math.Min(v, 20) : game;
		}

		/// <summary>Seconds a new line stays: the player's number (1..120) while Tweaks is on, else the game's.</summary>
		public static float Seconds(bool chat, float game)
		{
			ModSettings s = Settings;
			if (!On || s == null) return game;
			int v = chat ? s.tweaksChatSeconds.Value : s.tweaksEventSeconds.Value;
			return v > 0 ? Math.Min(v, 120) : game;
		}

		/// <summary>An option changed: new lines use it (as the mod, which set the game's fields for the next lines).</summary>
		internal static void OptionsChanged() { }

		internal static void KeysChanged() => Keys.Dirty();

		// ------------------------------------------------------------------ history (History.cs)

		private sealed class Item
		{
			public bool Chat;
			public DateTime Time;
			public float Created;
			public string Text;
		}

		private const int MaxItems = 5000;
		private static readonly List<Item> items = new List<Item>();
		private static readonly HashSet<long> seen = new HashSet<long>();

		/// <summary>A line was added, the history was cleared, or the switch changed.</summary>
		public static event Action HistoryChanged;

		public static int HistoryCount => items.Count;

		/// <summary>ChatInterface.Awake (once per match scene): a new match drops the previous lines; the same match rebuilt within a minute keeps them.</summary>
		public static void MatchUiCreated()
		{
			if (items.Count > 0 && (DateTime.Now - items[items.Count - 1].Time).TotalMinutes < 1) return;
			items.Clear();
			seen.Clear();
			ModEvents.Raise(HistoryChanged, "history");
		}

		/// <summary>ChatInterface / LogInterface.Add: every line (the interfaces add the same entries again when they rebuild; those are skipped).</summary>
		public static void Record(bool chat, Log.Entry entry)
		{
			if (!On) return;
			try
			{
				float created = Time.unscaledTime - entry.Age;
				string text;
				try { text = entry.Message != null ? entry.Message.Render() : string.Empty; }
				catch (Exception) { text = "(message could not be rendered)"; }
				if (string.IsNullOrEmpty(text)) return;
				if (!seen.Add(KeyOf(chat, created, text))) return;
				items.Add(new Item { Chat = chat, Time = DateTime.Now, Created = created, Text = text });
				if (items.Count > MaxItems)
				{
					items.RemoveRange(0, items.Count - MaxItems);
					seen.Clear();
					foreach (Item it in items) seen.Add(KeyOf(it.Chat, it.Created, it.Text));
				}
				ModEvents.Raise(HistoryChanged, "history");
			}
			catch (Exception e) { Debug.LogWarning("[Mods] history: " + e.Message); }
		}

		private static long KeyOf(bool chat, float created, string text) =>
			((long)Mathf.RoundToInt(created * 10f) * 397L) ^ text.GetHashCode() ^ ((chat ? 1L : 0L) << 40);

		/// <summary>The newest <paramref name="max"/> lines of the wanted kinds, oldest first, as one rich text block.</summary>
		public static string Render(bool chat, bool events, int max)
		{
			List<Item> picked = new List<Item>();
			for (int i = items.Count - 1; i >= 0 && picked.Count < max; i--)
			{
				Item it = items[i];
				if ((it.Chat && chat) || (!it.Chat && events)) picked.Add(it);
			}
			picked.Reverse();
			StringBuilder sb = new StringBuilder();
			foreach (Item it in picked)
			{
				sb.Append("<color=#8a8f98>").Append(it.Time.ToString("HH:mm:ss")).Append("</color>  ");
				if (!it.Chat && chat) sb.Append("<color=#c9a66b>*</color> ");
				sb.Append(it.Text).Append('\n');
			}
			return sb.Length == 0 ? T("history.empty") : sb.ToString();
		}

		private static readonly Regex Tags = new Regex("<[^>]+>", RegexOptions.Compiled);

		/// <summary>Writes the whole history to &lt;persistent data&gt;\history\history-yyyyMMdd-HHmmss.txt (rich text removed); returns the path.</summary>
		public static string Save()
		{
			string dir = Path.Combine(Application.persistentDataPath, "history");
			Directory.CreateDirectory(dir);
			string path = Path.Combine(dir, "history-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
			List<string> lines = new List<string>(items.Count);
			foreach (Item it in items) lines.Add($"{it.Time:HH:mm:ss} [{(it.Chat ? "chat " : "event")}] {Tags.Replace(it.Text, string.Empty)}");
			File.WriteAllLines(path, lines, new UTF8Encoding(false));
			return path;
		}

		// ------------------------------------------------------------------ settings rows (GameSettings.cs: Settings > Game, "Interface tweaks")

		/// <summary>The mod's block under the built-in mods' switches (always shown, as the mod's; with Tweaks off the numbers do nothing).</summary>
		public static void BuildGameSettings(SettingSetInterface target)
		{
			ModSettings s = Settings;
			if (s == null || !ModFeatures.Tweaks.Available) return;
			target.AddHeader(ModRows.Raw(T("settings.title")));
			Slider(target, T("settings.chatLines"), s.tweaksChatLines, 20);
			Slider(target, T("settings.chatSeconds"), s.tweaksChatSeconds, 120);
			Slider(target, T("settings.eventLines"), s.tweaksEventLines, 20);
			Slider(target, T("settings.eventSeconds"), s.tweaksEventSeconds, 120);
			ModRows.Info(target, T("settings.zeroKeeps"), false);
			ModRows.ButtonRow(target, T("history.title"), T("common.open"), HistoryUi.Toggle);
			// the Castle tick goes with the keys; here only when the Input panel has no tick widget
			SettingSetInterface input = ModSwitchRows.PanelOf(SettingsPage.Input);
			if (input == null || !input.TryGetPrefab(typeof(bool), out _)) CastleTick(target, s);
		}

		/// <summary>Settings > Input: the two build keys (the game's own key-binding rows) under a heading, the Castle tick, a short info line.</summary>
		public static void BuildInputSettings(SettingSetInterface target)
		{
			ModSettings s = Settings;
			if (s == null || !ModFeatures.Tweaks.Available) return;
			if (!target.TryGetPrefab(typeof(InputSettings.InputSetting.Path), out AbstractSettingInterface keyPrefab)) return;
			target.AddHeader(ModRows.Raw(Mod.Name));
			KeyRow(target, keyPrefab, T("hotkey.pickaxe.title"), s.tweaksPickaxeKey);
			KeyRow(target, keyPrefab, T("hotkey.burn.title"), s.tweaksBurnKey);
			if (target.TryGetPrefab(typeof(bool), out _)) CastleTick(target, s);
			ModRows.Info(target, T("settings.keysInfo"), false);
			ModRows.Row(target, "foot", 64f); // the window's Close button lies over the end of the list: the last text can be scrolled above it
		}

		private static void CastleTick(SettingSetInterface target, ModSettings s)
		{
			if (!target.TryGetPrefab(typeof(bool), out AbstractSettingInterface tick)) return;
			AbstractSettingInterface w = ModRows.Entry(target, T("settings.burnCastle")).InstantiateContent(tick);
			w.BindSetting(s.tweaksBurnCastle);
		}

		private static void Slider(SettingSetInterface target, string title, SettingSet.Setting<int> setting, int max)
		{
			ModRows.Slider(target, title, 0, max, 1, () => setting.Value, v =>
			{
				setting.Value = v;
				return true;
			}, out Action _);
		}

		private static void KeyRow(SettingSetInterface target, AbstractSettingInterface prefab, string title, SettingSet.Setting<InputSettings.InputSetting.Path> setting)
		{
			AbstractSettingInterface w = ModRows.Entry(target, title).InstantiateContent(prefab);
			w.BindSetting(setting);
			w.Interactable = true;
		}

		// ------------------------------------------------------------------ build keys (BuildHotkeys.cs)

		/// <summary>Polls the two keys while the build interface is shown (and Tweaks is on); off otherwise.</summary>
		private sealed class Keys : MonoBehaviour
		{
			private static Keys instance;
			private static ButtonControl pickaxe, burn;
			private static string pickaxePath, burnPath;

			public static void Dirty()
			{
				pickaxe = burn = null;
				pickaxePath = burnPath = null;
			}

			/// <summary>BuildInterface shown / hidden or the switch changed.</summary>
			public static void Follow()
			{
				bool want = ModFeatures.Tweaks.IsOn && BuildInterface.Shown != null;
				if (want && instance == null)
				{
					GameObject go = new GameObject("Built-in Tweaks keys") { hideFlags = HideFlags.HideAndDontSave };
					if (Application.isPlaying) DontDestroyOnLoad(go);
					instance = go.AddComponent<Keys>();
				}
				if (instance != null && instance.gameObject.activeSelf != want) instance.gameObject.SetActive(want);
			}

			private static ButtonControl Resolve(string path, ref string cachedPath, ref ButtonControl cached)
			{
				if (cached != null && cachedPath == path && cached.device == Keyboard.current) return cached;
				cachedPath = path;
				cached = string.IsNullOrEmpty(path) ? null : InputSystem.FindControl(path) as ButtonControl;
				return cached;
			}

			/// <summary>A text field has the keyboard (the chat): keys type, they do not act.</summary>
			private static bool Typing()
			{
				EventSystem es = EventSystem.current;
				GameObject selected = es != null ? es.currentSelectedGameObject : null;
				if (selected == null) return false;
				TMPro.TMP_InputField tmp = selected.GetComponent<TMPro.TMP_InputField>();
				if (tmp != null && tmp.isFocused) return true;
				UnityEngine.UI.InputField field = selected.GetComponent<UnityEngine.UI.InputField>();
				return field != null && field.isFocused;
			}

			private void Update()
			{
				BuildInterface ui = BuildInterface.Shown;
				ModSettings s = Settings;
				if (ui == null || s == null || !ModFeatures.Tweaks.IsOn || Keyboard.current == null) return;
				ButtonControl p = Resolve(s.tweaksPickaxeKey.Value.value, ref pickaxePath, ref pickaxe);
				ButtonControl b = Resolve(s.tweaksBurnKey.Value.value, ref burnPath, ref burn);
				bool pickaxeDown = p != null && p.wasPressedThisFrame;
				bool burnDown = b != null && b.wasPressedThisFrame;
				if (!pickaxeDown && !burnDown) return;
				if (Typing() || SettingSetsInterface.IsOpen) return; // typing in the chat, or binding a key in the Settings window
				try
				{
					if (pickaxeDown) ui.ModPickaxe();
					if (burnDown) ui.ModBurnUnderMouse(s.tweaksBurnCastle.Value);
				}
				catch (Exception e) { Debug.LogWarning("[Mods] build keys: " + e.Message); }
			}
		}
	}

	/// <summary>
	/// Tweaks' History window (HistoryWindow.cs: All / Chat / Events, Save, the newest 400 lines, a status line) and its top-bar button (the game's
	/// research icon, order 20, as the mod's), shown while Tweaks is on.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class HistoryUi : MonoBehaviour
	{
		private const string WindowKey = "tweaks.history";
		private const int MaxLines = 400; // one TextMeshPro text holds about 16k characters; 400 short lines stay below that
		private static int filter; // 0 all, 1 chat, 2 events
		private static Sprite researchIcon;

		private Action<bool> onFeature;
		private Action onLanguage;

		private static string T(string key, params object[] values) => TweaksQol.T(key, values);

		public static void AttachTo(Transform hud)
		{
			if (hud == null || hud.GetComponentInChildren<HistoryUi>(true) != null) return;
			GameObject b = ModHudButtons.Add(hud, "History", ResearchIcon(), Toggle, 20);
			if (b != null) b.AddComponent<HistoryUi>();
		}

		/// <summary>The game's "research" icon (the mod's top-bar icon name), from the loaded sprites.</summary>
		private static Sprite ResearchIcon()
		{
			if (researchIcon != null) return researchIcon;
			foreach (Sprite s in Resources.FindObjectsOfTypeAll<Sprite>())
				if (s != null && s.name == "research") return researchIcon = s;
			return null;
		}

		private void Awake()
		{
			onFeature = _ => Refresh();
			onLanguage = Refresh;
			ModFeatures.Tweaks.Changed += onFeature;
			ModTexts.LanguageChanged += onLanguage;
			Refresh();
		}

		private void OnDestroy()
		{
			ModFeatures.Tweaks.Changed -= onFeature;
			ModTexts.LanguageChanged -= onLanguage;
		}

		private void Refresh()
		{
			bool show = ModFeatures.Tweaks.Available && ModFeatures.Tweaks.IsOn;
			ModHudButtons.SetTooltip(gameObject, T("history.tooltip"));
			if (gameObject.activeSelf != show) gameObject.SetActive(show);
			if (!show) ModWindow.Find(WindowKey)?.Close();
		}

		public static void Toggle()
		{
			ModWindow open = ModWindow.Find(WindowKey);
			if (open != null)
			{
				open.Close();
				return;
			}
			string[] tabs = { T("history.all"), T("history.chat"), T("history.events") };
			ModWindow w = ModWindow.Open(WindowKey, T("history.title"), new Vector2(900f, 760f), Build, tabs, filter, tab =>
			{
				if (filter == tab) return;
				filter = tab;
				ModWindow.Find(WindowKey)?.Rebuild();
			});
			if (w == null) return;
			w.AddFooterButton(T("history.save"), () =>
			{
				string text;
				try { text = T("history.saved", TweaksQol.Save()); }
				catch (Exception e) { text = T("history.failed", e.Message); }
				ModWindow open2 = ModWindow.Find(WindowKey);
				Label line = open2 != null ? open2.GetComponentInChildren<HistoryStatus>(true)?.Line : null;
				if (line != null) line.SetText(ModRows.Raw(text));
			});
		}

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			Label text = ModRows.Info(body, string.Empty, false, Color.white);
			Label status = ModRows.Info(body, string.Empty, false);
			status.gameObject.AddComponent<HistoryStatus>().Line = status;
			UnityEngine.UI.ScrollRect scroll = body.GetComponentInChildren<UnityEngine.UI.ScrollRect>(true);
			void Redraw()
			{
				bool chat = filter != 2, events = filter != 1;
				text.SetText(ModRows.Raw(TweaksQol.Render(chat, events, MaxLines)));
				status.SetText(ModRows.Raw(T("history.status", TweaksQol.HistoryCount, MaxLines)));
				if (scroll != null)
				{
					Canvas.ForceUpdateCanvases();
					scroll.verticalNormalizedPosition = 0f; // the newest lines
				}
			}
			Redraw();
			Action redraw = Redraw;
			ModUi.Bind(w, () => TweaksQol.HistoryChanged += redraw, () => TweaksQol.HistoryChanged -= redraw);
			ModUi.Bind(w, () => ModTexts.LanguageChanged += w.Rebuild, () => ModTexts.LanguageChanged -= w.Rebuild);
		}

		/// <summary>Marks the window's status line (Save writes its result there).</summary>
		private sealed class HistoryStatus : MonoBehaviour
		{
			public Label Line;
		}
	}
}
