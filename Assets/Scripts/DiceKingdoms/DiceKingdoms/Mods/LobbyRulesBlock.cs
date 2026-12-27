using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using TMPro;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The "Mods" list in the lobby settings panel, below the game's own settings (ModBridge's LobbyPanel): one line per feature - its name, its
	/// on/off tick when it has one, and [Open] for its other settings (its own window, or the heading's: <see cref="ModRuleWindows"/>) - in the
	/// sections World, Buildings, Extra gameplay, Match and, for what has no place in <see cref="places"/>, Other. Descriptions are tooltips.
	/// The host (Steam owner) edits before the match, everybody else sees the host's values. The lines follow the rules' events; the list is made
	/// again only when its lines or the language change (one frame later, never from inside a click of one of its own lines).
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class LobbyRulesBlock : MonoBehaviour
	{
		private enum Section
		{
			World,
			Buildings,
			Gameplay,
			Match,
			Other
		}

		/// <summary>Where a heading (by its key) or a tick without a heading (by the rule's key) is listed.</summary>
		private static readonly Dictionary<string, (Section section, int order)> places = new Dictionary<string, (Section, int)>(StringComparer.Ordinal)
		{
			["mod.lobbyrules.islands"] = (Section.World, 10), // Game values: 20
			["mod.limits"] = (Section.Buildings, 10), // Technology limits: 20
			["mod.casino"] = (Section.Gameplay, 10),
			["mod.upkeep"] = (Section.Gameplay, 20),
			["mod.revive"] = (Section.Gameplay, 30),
			["mod.speedup"] = (Section.Match, 10),
			["tweaks.anonymousAttacks"] = (Section.Match, 20),
			["mod.cheats"] = (Section.Match, 30)
		};

		/// <summary>One line of the list: a tick (<see cref="On"/>), a window (<see cref="Open"/>), or both.</summary>
		private sealed class Line
		{
			public (Section section, int order) Place;
			public string Title;
			public string Tip;
			public LobbyRule<bool> On;
			public Action Open;

			/// <summary>The rules behind [Open]; null for a window that always has something to show.</summary>
			public List<ILobbyRule> Others;

			public FeatureLine Row;

			/// <summary>[Open] is grey while there is nothing to set (Upkeep's numbers while Upkeep is off).</summary>
			public void Refresh()
			{
				if (Row.Root == null) return; // the scene is closing
				bool ownWindow = Open != null && Others == null;
				bool more = ownWindow || Others != null && AnyVisible(Others);
				bool shown = more || On != null && On.Visible;
				if (Row.Root.activeSelf != shown) Row.Root.SetActive(shown);
				if (Row.Open != null) Row.Open.Interactable = more;
				if (Row.Tick == null) return;
				Row.Tick.Value = On.Live;
				Row.Tick.Interactable = On.Editable && (ownWindow || On.Visible);
			}
		}

		/// <summary>Height of the frame's bottom line with a little air (canvas units).</summary>
		private const float FrameLine = 5f;

		private static readonly ModIdentity texts = new ModIdentity("dk-rebuild.lobby", "Lobby list", "1.0.0");

		private readonly List<Line> lines = new List<Line>();
		private readonly List<ILobbyRule> watched = new List<ILobbyRule>();
		private SettingSetInterface panel;
		private Label warnings;
		private bool regenerateQueued;
		private Action onRefresh;
		private Action onStructure;
		private Action<ILobbyRule> onRegistered;
		private Action<bool> onSwitch;
		private Action<ulong> onMemberData;

		/// <summary>A text of the lobby list and its rule windows (ModBridge's own texts) in the game's language.</summary>
		internal static string T(string key)
		{
			BuiltInTexts.Load(texts, "lobby");
			return BuiltInTexts.T(texts, key);
		}

		/// <summary>Adds the list to a lobby settings panel (once).</summary>
		public static void AttachTo(SettingSetInterface panel)
		{
			if (panel != null && panel.GetComponent<LobbyRulesBlock>() == null)
				panel.gameObject.AddComponent<LobbyRulesBlock>();
		}

		private void Awake()
		{
			panel = GetComponent<SettingSetInterface>();
			// the scroll view ends at the panel's outer edge: rows are cut off above the frame's bottom line instead of covering it
			UnityEngine.UI.RectMask2D mask = panel.GetComponentInChildren<UnityEngine.UI.RectMask2D>(true);
			if (mask != null) mask.padding = new Vector4(0f, FrameLine, 0f, 0f);
			onRefresh = Refresh;
			onStructure = RequestRegenerate;
			onRegistered = _ => RequestRegenerate();
			onSwitch = _ => RequestRegenerate();
			onMemberData = _ => RefreshWarnings();
			panel.Generated += Build;
			LobbyRules.Registered += onRegistered;
			LobbyGroups.Changed += onStructure;
			ModFeatures.ListChanged += onStructure;
			ModFeatures.LobbyRules.Changed += onSwitch;
			ModTexts.LanguageChanged += onStructure;
			ModLobby.Changed += onRefresh;
			ModLobby.FrozenChanged += onRefresh;
			ModLobby.MemberDataChanged += onMemberData;
		}

		private void OnDestroy()
		{
			if (panel != null) panel.Generated -= Build;
			LobbyRules.Registered -= onRegistered;
			LobbyGroups.Changed -= onStructure;
			ModFeatures.ListChanged -= onStructure;
			ModFeatures.LobbyRules.Changed -= onSwitch;
			ModTexts.LanguageChanged -= onStructure;
			ModLobby.Changed -= onRefresh;
			ModLobby.FrozenChanged -= onRefresh;
			ModLobby.MemberDataChanged -= onMemberData;
			Forget();
		}

		private void OnDisable() => regenerateQueued = false; // a closed panel makes its rows again when it is opened

		private void RequestRegenerate()
		{
			if (regenerateQueued || !isActiveAndEnabled) return;
			regenerateQueued = true;
			StartCoroutine(RegenerateNextFrame());
		}

		private IEnumerator RegenerateNextFrame()
		{
			yield return null;
			regenerateQueued = false;
			panel.Regenerate();
		}

		/// <summary>Drops the lines of the rows the panel has just thrown away.</summary>
		private void Forget()
		{
			for (int i = 0; i < watched.Count; i++) watched[i].ValueChanged -= onRefresh;
			watched.Clear();
			lines.Clear();
			warnings = null;
		}

		// ------------------------------------------------------------------ build

		private void Build(SettingSetInterface target)
		{
			Forget();
			target.AddHeader(ModRows.Raw(T("panel.title")));
			warnings = ModRows.Info(target, string.Empty, true, ModRows.WarningColor);
			TextMeshProUGUI warningText = warnings.GetComponentInChildren<TextMeshProUGUI>(true);
			if (warningText != null) warningText.margin = new Vector4(50f, 0f, 28f, 6f); // clear of the gear button and the scroll bar

			Draw(target, new Line { Title = ModPresets.T("title"), Tip = ModPresets.T("help"), Open = PresetsUi.Toggle });
			Section? section = null;
			foreach (Line line in Collect().OrderBy(l => l.Place)) // a stable sort: equal places keep the registration order
			{
				if (line.Place.section != section)
				{
					section = line.Place.section;
					ModRows.Heading(target, T("section." + section.ToString().ToLowerInvariant()), 18f, ModRows.Gold, 8f);
				}
				Draw(target, line);
			}
			ModRows.Row(target, "end", 8f); // the last line keeps clear of the box's frame

			// any rule can show or grey out another one's line, and a value away from its default needs every member (the warnings)
			IReadOnlyList<ILobbyRule> all = LobbyRules.All;
			for (int i = 0; i < all.Count; i++)
			{
				all[i].ValueChanged += onRefresh;
				watched.Add(all[i]);
			}
			Refresh();
		}

		private void Draw(SettingSetInterface target, Line line)
		{
			line.Row = ModRows.Feature(target, line.Title, line.Tip, line.On != null, T("open"), line.Open);
			LobbyRule<bool> on = line.On;
			Toggle tick = line.Row.Tick;
			if (tick != null)
			{
				tick.onChange += value =>
				{
					if (value != on.Live && !on.TrySet(value)) tick.Value = on.Live; // refused: back to the host's value
				};
			}
			lines.Add(line);
		}

		/// <summary>Every line below Presets, not sorted yet.</summary>
		private static List<Line> Collect()
		{
			List<Line> found = new List<Line>();
			if (LobbyRulesFeature.Rules != null && ModFeatures.LobbyRules.IsOn)
				found.Add(new Line { Place = (Section.World, 20), Title = ModRuleWindows.L("values.title", "Game values"), Tip = ModRuleWindows.L("values.tip", null), Open = ModRuleWindows.ToggleValues });
			if (TechLimitsFeature.Rule != null)
				found.Add(new Line { Place = (Section.Buildings, 20), Title = TechLimitsFeature.T("window.title"), Tip = TechLimitsFeature.T("window.tip"), Open = TechLimitsUi.Toggle });

			IReadOnlyList<LobbyGroup> groups = LobbyGroups.All;
			for (int i = 0; i < groups.Count; i++)
			{
				LobbyGroup group = groups[i];
				List<ILobbyRule> rules = ModRuleWindows.RulesOf(group);
				if (rules.Count == 0) continue;
				List<ILobbyRule> others = ModRuleWindows.Others(rules);
				LobbyRule<bool> on = others.Count < rules.Count ? (LobbyRule<bool>)rules[0] : null;
				Line line = new Line
				{
					Place = PlaceOf(group.Key),
					Title = group.Title,
					// a heading without a description: the names of what is behind [Open]
					Tip = group.Description ?? on?.Description ?? string.Join(", ", others.Select(r => r.Title)),
					On = on
				};
				if (group.CustomWindow != null) line.Open = group.CustomWindow;
				else if (others.Count > 0)
				{
					line.Open = () => ModRuleWindows.ToggleGroup(group);
					line.Others = others;
				}
				found.Add(line);
			}

			IReadOnlyList<ILobbyRule> all = LobbyRules.All;
			for (int i = 0; i < all.Count; i++)
			{
				ILobbyRule rule = all[i];
				if (rule.Group != null || rule.OwnWindow || rule.Kind == LobbyRuleKind.Text) continue;
				if (rule is LobbyRule<bool> tick) found.Add(new Line { Place = PlaceOf(rule.Key), Title = rule.Title, Tip = rule.Description, On = tick });
				else Debug.LogWarning("[Mods] lobby list: '" + rule.Key + "' has no line (only ticks can stand without a heading).");
			}
			return found;
		}

		private static (Section section, int order) PlaceOf(string key) => places.TryGetValue(key, out (Section, int) place) ? place : (Section.Other, 0);

		private static bool AnyVisible(List<ILobbyRule> rules)
		{
			for (int i = 0; i < rules.Count; i++)
				if (rules[i].Visible) return true;
			return false;
		}

		// ------------------------------------------------------------------ refresh

		private void Refresh()
		{
			for (int i = 0; i < lines.Count; i++) lines[i].Refresh();
			RefreshWarnings();
		}

		/// <summary>ModCore's "... does not have ..." lines (English), under the list's title while there are any.</summary>
		private void RefreshWarnings()
		{
			if (warnings == null) return;
			List<string> now = LobbyRules.Warnings();
			warnings.gameObject.SetActive(now.Count > 0);
			if (now.Count > 0) warnings.SetText(ModRows.Raw(string.Join("\n", now)));
		}
	}
}
