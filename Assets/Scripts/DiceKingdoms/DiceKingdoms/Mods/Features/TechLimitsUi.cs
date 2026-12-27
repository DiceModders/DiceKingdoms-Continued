using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The Technology limits window ([Open] on its line of the lobby list), laid out as the mod's LimitsWindow: help line; a building and a
	/// technology drop-down (the game's own names in its language; buildable base buildings in the game's order, mod buildings included; every
	/// technology) with Add (a new pair: no limit before, the smallest limit after); the status line; then per pair "building + technology
	/// [Remove]" with "Before learning" / "After learning"  [-] value [+] (0 = "No limit", walls step by their bulk size), or what to do while there
	/// is none; "Remove all" at the bottom. Host only while the lobby is open; everybody else sees the host's pairs. The list is made again when
	/// pairs are added or removed; its numbers are redrawn when they change.
	/// </summary>
	public static class TechLimitsUi
	{
		private const string WindowKey = "techlimits.window";
		private const float TitleRow = 42f, ValueRow = 38f, Gap = 8f, AddWidth = 120f, RemoveWidth = 110f, ValueWidth = 130f;

		public sealed class Entry
		{
			public int Id;
			public string Name;
			public int Step = 1;
		}

		private static int pickBuilding, pickTech;

		private static string T(string key, params object[] args) => TechLimitsFeature.T(key, args);

		public static void Toggle()
		{
			ModWindow open = ModWindow.Find(WindowKey);
			if (open != null) open.Close();
			else Open();
		}

		private static void Open()
		{
			ModWindow w = ModWindow.Open(WindowKey, T("window.title"), new Vector2(800f, 680f), Build);
			if (w == null) return;
			ButtonLabel all = w.AddFooterButton(T("removeAll"), () => TechLimitsFeature.RemoveAll());
			Action editable = () => all.Interactable = TechLimitsFeature.Editable && TechLimitsFeature.Count > 0;
			editable();
			ModLobby.Changed += editable;
			ModLobby.FrozenChanged += editable;
			TechLimitsFeature.Changed += editable;
			w.Closed += () =>
			{
				ModLobby.Changed -= editable;
				ModLobby.FrozenChanged -= editable;
				TechLimitsFeature.Changed -= editable;
			};
		}

		// ------------------------------------------------------------------ catalog (Catalog.cs)

		/// <summary>Every buildable base building of the game's list (the castle has no cost), in the build bar's order, mod buildings included.</summary>
		public static List<Entry> AllBuildings()
		{
			List<Entry> list = new List<Entry>();
			HashSet<int> seen = new HashSet<int>();
			try
			{
				BuildingTypes types = ModBalance.BuildingTypesAsset;
				BuildingTypes[] found = types != null ? new[] { types } : Resources.FindObjectsOfTypeAll<BuildingTypes>();
				foreach (BuildingTypes t in found)
				{
					BuildingType[] all = t != null ? t.Types : null;
					if (all == null) continue;
					foreach (BuildingType type in all)
					{
						if (type == null || !type.IsBuildable) continue;
						if (ModBuildingLimits.BaseOf(type.name) != type.name) continue; // an upgraded building counts with its base building
						if (!seen.Add((int)type.name)) continue;
						list.Add(new Entry { Id = (int)type.name, Name = BuildingTitle((int)type.name), Step = Math.Max(1, type.bulkSize) });
					}
					if (list.Count > 0) break;
				}
			}
			catch (Exception e) { Debug.LogError("[Mods] technology limits (building list): " + e.Message); }
			return list;
		}

		/// <summary>Every technology: the game's names plus every technology of the game's technology lists, by number.</summary>
		public static List<Entry> AllTechnologies()
		{
			SortedSet<int> ids = new SortedSet<int>();
			foreach (TechnologyName t in Enum.GetValues(typeof(TechnologyName))) ids.Add((int)t);
			try
			{
				foreach (Technologies techs in Resources.FindObjectsOfTypeAll<Technologies>())
				{
					Technology[] values = techs != null ? techs.Values : null;
					if (values == null) continue;
					foreach (Technology t in values)
						if (t != null) ids.Add((int)t.name);
				}
			}
			catch (Exception e) { Debug.LogError("[Mods] technology limits (technology list): " + e.Message); }
			List<Entry> list = new List<Entry>();
			foreach (int id in ids) list.Add(new Entry { Id = id, Name = TechnologyTitle(id) });
			return list;
		}

		public static string BuildingTitle(int id)
		{
			string name = ((BuildingTypeName)id).ToString(); // FARM, SORCERER_TOWER ...; a mod's building: its number (the Casino: 24)
			return ModTexts.Game("building." + name + ".name", Nice(name, "building.fallback"));
		}

		public static string TechnologyTitle(int id)
		{
			string name = ((TechnologyName)id).ToString();
			return ModTexts.Game("technology." + name + ".name", Nice(name, "technology.fallback"));
		}

		/// <summary>"SORCERER_TOWER" -> "Sorcerer tower"; a number -> "Building 24" (only when the game has no name for it).</summary>
		private static string Nice(string name, string numberKey)
		{
			if (name.Length > 0 && char.IsDigit(name[0])) return T(numberKey, name);
			StringBuilder sb = new StringBuilder();
			foreach (char ch in name)
			{
				if (ch == '_')
				{
					sb.Append(' ');
					continue;
				}
				sb.Append(sb.Length == 0 ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch));
			}
			return sb.ToString();
		}

		// ------------------------------------------------------------------ the window

		private static void Build(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			List<Entry> buildings = AllBuildings();
			List<Entry> techs = AllTechnologies();
			pickBuilding = Math.Clamp(pickBuilding, 0, Math.Max(0, buildings.Count - 1));
			pickTech = Math.Clamp(pickTech, 0, Math.Max(0, techs.Count - 1));
			List<ButtonLabel> edit = new List<ButtonLabel>();
			List<Action> refreshers = new List<Action>();
			ButtonLabel template = ModRows.ButtonTemplate(body);

			ModRows.Info(body, T("window.help"), false);
			RectTransform picks = ModRows.Row(body, "add", TitleRow);
			// the two drop-downs share what [Add] leaves of the row
			float add = AddWidth + Gap, half = add * 0.5f + Gap * 0.5f;
			Dropdown buildingPick = ModRows.NewDropdown(body, picks, NamesOf(buildings), pickBuilding, i => pickBuilding = i);
			ModRows.Place(buildingPick, 0f, 0.5f, ModRows.Side, -half);
			Dropdown techPick = ModRows.NewDropdown(body, picks, NamesOf(techs), pickTech, i => pickTech = i);
			ModRows.Place(techPick, 0.5f, 1f, Gap - half, -ModRows.Side - add);
			Label status = null;
			void Status(string text) => status.SetText(ModRows.Raw(text));
			ButtonLabel addButton = ModRows.NewButton(template, picks, T("add"), () =>
			{
				string refused = AddPicked(buildings, techs);
				if (refused != null) Status(refused);
			});
			ModRows.Place(addButton, 1f, 1f, -ModRows.Side - AddWidth, -ModRows.Side);
			edit.Add(addButton);
			status = ModRows.Info(body, string.Empty, false, Color.white);
			ModRows.Separator(body, false);

			string shownKeys = Keys();
			foreach (TechLimitsFeature.Pair pair in TechLimitsFeature.All) BuildPair(body, template, pair, StepOf(buildings, pair.Building), edit, refreshers, Status);
			if (TechLimitsFeature.Count == 0)
			{
				Label hint = ModRows.Info(body, string.Empty, false);
				TMPro.TextMeshProUGUI text = hint.GetComponent<TMPro.TextMeshProUGUI>();
				text.alignment = TMPro.TextAlignmentOptions.Center;
				text.margin = new Vector4(ModRows.Side, 24f, ModRows.Side, 8f);
				refreshers.Add(() => hint.SetText(ModRows.Raw(T(TechLimitsFeature.Editable ? "emptyHint" : "empty"))));
			}

			void Refresh()
			{
				for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
				bool editable = TechLimitsFeature.Editable;
				for (int i = 0; i < edit.Count; i++) edit[i].Interactable = editable;
				buildingPick.Interactable = editable;
				techPick.Interactable = editable;
				Status((TechLimitsFeature.On ? string.Empty : T("switchOff") + " ") + (editable ? T("host") : T("readonly")) + " "
					+ (TechLimitsFeature.Count == 0 ? string.Empty : T("count", TechLimitsFeature.Count) + " ") + T("onlyAll"));
			}
			Refresh();
			Action refresh = Refresh, reopen = Open;
			Action pairs = () =>
			{
				if (Keys() != shownKeys) w.Rebuild();
				else Refresh();
			};
			ModUi.Bind(w, () => TechLimitsFeature.Changed += pairs, () => TechLimitsFeature.Changed -= pairs);
			ModUi.Bind(w, () => ModLobby.Changed += refresh, () => ModLobby.Changed -= refresh); // the host can change, a match can start
			ModUi.Bind(w, () => ModLobby.FrozenChanged += refresh, () => ModLobby.FrozenChanged -= refresh);
			ModUi.Bind(w, () => ModTexts.LanguageChanged += reopen, () => ModTexts.LanguageChanged -= reopen);
		}

		/// <summary>Adds the picked pair (no limit before, the smallest limit after; the host changes both); the reason when it cannot be added, else null.</summary>
		private static string AddPicked(List<Entry> buildings, List<Entry> techs)
		{
			if (buildings.Count == 0 || techs.Count == 0) return T("notLoaded");
			if (!TechLimitsFeature.Editable) return T("hostOnly");
			Entry b = buildings[pickBuilding], t = techs[pickTech];
			if (TechLimitsFeature.Get(TechLimitsFeature.KeyOf(b.Id, t.Id)) != null) return T("exists");
			if (TechLimitsFeature.Count >= TechLimitsFeature.MaxPairs) return T("full", TechLimitsFeature.MaxPairs);
			return TechLimitsFeature.Add(b.Id, t.Id, 0, b.Step) ? null : T("hostOnly");
		}

		private static List<string> NamesOf(List<Entry> entries)
		{
			List<string> names = new List<string>(entries.Count);
			for (int i = 0; i < entries.Count; i++) names.Add(entries[i].Name);
			return names;
		}

		private static int StepOf(List<Entry> buildings, int id)
		{
			for (int i = 0; i < buildings.Count; i++)
				if (buildings[i].Id == id) return buildings[i].Step;
			return 1;
		}

		private static string Keys()
		{
			StringBuilder sb = new StringBuilder();
			foreach (TechLimitsFeature.Pair p in TechLimitsFeature.All) sb.Append(p.Key).Append(';');
			return sb.ToString();
		}

		/// <summary>"building + technology   [Remove]" and its two numbers.</summary>
		private static void BuildPair(SettingSetInterface body, ButtonLabel template, TechLimitsFeature.Pair pair, int step, List<ButtonLabel> edit,
			List<Action> refreshers, Action<string> status)
		{
			string key = pair.Key;
			RectTransform row = ModRows.Row(body, "pair", TitleRow);
			Label title = ModRows.Text(body, row, T("pair", BuildingTitle(pair.Building), TechnologyTitle(pair.Technology)), TMPro.TextAlignmentOptions.Left, 20f);
			title.Color = ModRows.Gold;
			ModRows.Place(title, 0f, 1f, ModRows.Side, -ModRows.Side - RemoveWidth - Gap);
			ButtonLabel remove = ModRows.NewButton(template, row, T("remove"), () =>
			{
				if (!TechLimitsFeature.Remove(key)) status(T("hostOnly"));
			});
			ModRows.Place(remove, 1f, 1f, -ModRows.Side - RemoveWidth, -ModRows.Side);
			edit.Add(remove);
			Number(body, template, T("before"), key, false, step, edit, refreshers, status);
			Number(body, template, T("after"), key, true, step, edit, refreshers, status);
		}

		/// <summary>"label   [-] value [+]": 0 shows as "No limit".</summary>
		private static void Number(SettingSetInterface body, ButtonLabel template, string label, string key, bool after, int step, List<ButtonLabel> edit,
			List<Action> refreshers, Action<string> status)
		{
			RectTransform row = ModRows.Row(body, "limit", ValueRow);
			float width = ModRows.StepperWidth(ValueWidth);
			ModRows.Place(ModRows.Text(body, row, label, TMPro.TextAlignmentOptions.Left), 0f, 1f, ModRows.Side + 24f, -ModRows.Side - width - Gap);
			(ButtonLabel minus, Label value, ButtonLabel plus) = ModRows.Stepper(body, template, row, 1f, -ModRows.Side - width, ValueWidth,
				d => Step(key, after, d * step, status));
			edit.Add(minus);
			edit.Add(plus);
			refreshers.Add(() =>
			{
				TechLimitsFeature.Pair p = TechLimitsFeature.Get(key);
				if (p == null) return;
				int v = after ? p.After : p.Before;
				value.SetText(ModRows.Raw(v <= 0 ? T("none") : v.ToString(CultureInfo.InvariantCulture)));
				value.Color = v <= 0 ? Color.white : ModRows.Gold;
			});
		}

		/// <summary>LimitsWindow.Step: clamped to 0 .. 999 rounded down to the step.</summary>
		private static void Step(string key, bool after, int delta, Action<string> status)
		{
			TechLimitsFeature.Pair p = TechLimitsFeature.Get(key);
			if (p == null) return;
			int max = TechLimitsFeature.MaxLimit - TechLimitsFeature.MaxLimit % Math.Abs(delta);
			int before = p.Before, afterValue = p.After;
			if (after) afterValue = Math.Clamp(afterValue + delta, 0, max);
			else before = Math.Clamp(before + delta, 0, max);
			if (!TechLimitsFeature.SetLimits(key, before, afterValue)) status(T("hostOnly"));
		}
	}
}
