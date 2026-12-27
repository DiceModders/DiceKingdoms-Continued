using System;
using System.Collections.Generic;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The lobby rules' own windows, opened with [Open] on a line of the lobby list (<see cref="LobbyRulesBlock"/>):
	/// <list type="bullet">
	/// <item>a heading's window (ModBridge GroupWindow): the heading's rules without its on/off tick (that one stays in the list), each with its
	/// description; the host edits, everybody else sees the host's values;</item>
	/// <item>Game values (LobbyRules ValuesWindow): tabs Units / Buildings / Technologies; the two ticks that switch the changed unit values and the
	/// changed building and technology values off without losing them; one section open at a time, a slider per value; a value set back to its base
	/// is removed (the mod's "Game" button); "Reset all" for the host.</item>
	/// </list>
	/// They close when the rules are fixed for the match (ModBridge closes its group window at match start) and when the language changes.
	/// </summary>
	public static class ModRuleWindows
	{
		private const string GroupPrefix = "rules.group:";
		private const string ValuesKey = "rules.values";
		private static readonly string[] StatTitles = { "Attack period", "Attack delay", "Aggro distance", "Range", "Parry", "Block arrow", "Miss chance" };

		/// <summary>A LobbyRules text in the game's language (the mod's texts.json), else <paramref name="fallback"/>.</summary>
		public static string L(string key, string fallback) => ModTexts.Lookup(BuiltInMods.LobbyRules, key, fallback);

		/// <summary>A LobbyRules text with values put in, else the English <paramref name="fallback"/> format.</summary>
		private static string LF(string key, string fallback, params object[] values)
		{
			TextSet set = ModTexts.Of(BuiltInMods.LobbyRules);
			if (set != null && set.Has(key)) return set.Format(key, values);
			return string.Format(System.Globalization.CultureInfo.InvariantCulture, fallback, values);
		}

		private static string[] Tabs => new[] { L("values.tab.units", "Units"), L("values.tab.buildings", "Buildings"), L("values.tab.technologies", "Technologies") };

		/// <summary>"Health  (Game 300)": a value's title with the game's own number.</summary>
		private static string WithGame(string title, int game) => title + "  (" + L("values.game", "game") + " " + game + ")";

		private static string Cost(string resource) => LF("values.cost", "Cost: {0}", L("res." + resource, resource));
		private static int valuesTab;
		private static string valuesSection;
		private static UnitStats unitStats;
		private static bool hooked;

		private static void Hook()
		{
			if (hooked) return;
			hooked = true;
			ModLobby.FrozenChanged += () =>
			{
				if (ModLobby.RulesFrozen) CloseAll();
			};
			ModTexts.LanguageChanged += CloseAll; // the titles and rows keep the texts they were made with
		}

		private static void CloseAll() => ModWindow.CloseAll(k => k.StartsWith("rules.", StringComparison.Ordinal));

		/// <summary>A heading's rules without its on/off switch (the first rule, when it is a tick) - ModBridge LobbyRulesScreen.Others.</summary>
		public static List<ILobbyRule> Others(List<ILobbyRule> rules)
		{
			if (rules.Count > 0 && rules[0].Kind == LobbyRuleKind.Toggle) return rules.GetRange(1, rules.Count - 1);
			return rules;
		}

		/// <summary>The rules of a heading that get rows (text rules carry data a window of their own edits).</summary>
		public static List<ILobbyRule> RulesOf(LobbyGroup group)
		{
			List<ILobbyRule> list = new List<ILobbyRule>();
			IReadOnlyList<ILobbyRule> all = LobbyRules.All;
			for (int i = 0; i < all.Count; i++)
				if (all[i].Group == group && all[i].Kind != LobbyRuleKind.Text) list.Add(all[i]);
			return list;
		}

		/// <summary>A rule's title in its heading's window (the window's title names the heading); the mod's name where mods mix (ModBridge).</summary>
		public static string WindowLabel(ILobbyRule rule, LobbyGroup group)
		{
			List<ILobbyRule> rules = RulesOf(group);
			for (int i = 0; i < rules.Count; i++)
				if (rules[i].Mod != rule.Mod) return rule.Title + " (" + rule.Mod.Name + ")";
			return rule.Title;
		}

		// ------------------------------------------------------------------ a heading's window

		public static void ToggleGroup(LobbyGroup group)
		{
			if (group == null) return;
			Hook();
			ModWindow w = ModWindow.Toggle(GroupPrefix + group.Key, group.Title, new Vector2(800f, 400f), window => BuildGroup(window, group));
			if (w != null) w.FitHeight(300f, 800f);
		}

		private static void BuildGroup(ModWindow w, LobbyGroup group)
		{
			SettingSetInterface body = w.Body;
			List<ILobbyRule> rules = Others(RulesOf(group));
			Label status = ModRows.Info(body, string.Empty, false);
			List<ModRow> rows = new List<ModRow>();
			for (int i = 0; i < rules.Count; i++)
			{
				ModRow row = ModRows.Rule(body, rules[i], WindowLabel(rules[i], group), w.Unbind);
				if (row != null) rows.Add(row);
			}
			void Refresh()
			{
				ModRows.Refresh(rows);
				bool anyVisible = false, anyEditable = false;
				for (int i = 0; i < rules.Count; i++)
				{
					anyVisible |= rules[i].Visible;
					anyEditable |= rules[i].Editable;
				}
				string text = !anyVisible ? LobbyRulesBlock.T("rules.nothingNow") : anyEditable ? string.Empty : LobbyRulesBlock.T("rules.hostOnly");
				status.SetText(ModRows.Raw(text));
				status.gameObject.SetActive(text.Length > 0);
			}
			Refresh();
			// a rule's value can show / hide another (e.g. the meteor limit only with "Game rule"); the host or the lobby can change
			Action refresh = Refresh;
			Action rebuild = w.Rebuild;
			Action<ILobbyRule> registered = _ => w.Rebuild();
			for (int i = 0; i < rules.Count; i++)
			{
				ILobbyRule r = rules[i];
				r.ValueChanged += refresh;
				w.Unbind.Add(() => r.ValueChanged -= refresh);
			}
			IReadOnlyList<ILobbyRule> all = LobbyRules.All;
			for (int i = 0; i < all.Count; i++)
			{
				ILobbyRule r = all[i];
				if (r.Group != group || rules.Contains(r)) continue;
				r.ValueChanged += refresh; // the heading's switch
				w.Unbind.Add(() => r.ValueChanged -= refresh);
			}
			ModLobby.Changed += refresh;
			ModLobby.FrozenChanged += refresh;
			LobbyGroups.Changed += rebuild;
			LobbyRules.Registered += registered;
			ModBuildingLimits.Changed += refresh; // Technology limits took over / gave back a building: its row locks / unlocks
			w.Unbind.Add(() =>
			{
				ModLobby.Changed -= refresh;
				ModLobby.FrozenChanged -= refresh;
				LobbyGroups.Changed -= rebuild;
				LobbyRules.Registered -= registered;
				ModBuildingLimits.Changed -= refresh;
			});
		}

		// ------------------------------------------------------------------ Game values

		public static void ToggleValues()
		{
			Hook();
			ModWindow w = ModWindow.Find(ValuesKey);
			if (w != null)
			{
				w.Close();
				return;
			}
			w = ModWindow.Open(ValuesKey, L("values.title", "Game values"), new Vector2(800f, 800f), BuildValues, Tabs, valuesTab, tab =>
			{
				if (valuesTab == tab) return;
				valuesTab = tab;
				valuesSection = null;
				ModWindow.Find(ValuesKey)?.Rebuild();
			});
			if (w == null) return;
			ButtonLabel reset = w.AddFooterButton(L("values.resetAll", "Reset all values"), () => LobbyRulesFeature.ResetAll());
			void Editable()
			{
				if (reset != null) reset.Interactable = LobbyRulesFeature.Editable;
			}
			Editable();
			Action editable = Editable;
			ModLobby.Changed += editable;
			ModLobby.FrozenChanged += editable;
			w.Closed += () =>
			{
				ModLobby.Changed -= editable;
				ModLobby.FrozenChanged -= editable;
			};
		}

		private static void BuildValues(ModWindow w)
		{
			SettingSetInterface body = w.Body;
			List<AbstractSettingInterface> widgets = new List<AbstractSettingInterface>();
			List<Action> refreshers = new List<Action>();
			RectTransform ticks = ModRows.Row(body, "ticks", 40f);
			Switch(w, ticks, LobbyRulesFeature.Rules.Units.Rule, 0f, 0.5f, ModRows.Side, -8f);
			Switch(w, ticks, LobbyRulesFeature.Rules.Balance.Rule, 0.5f, 1f, 8f, -ModRows.Side);
			Label status = ModRows.Info(body, string.Empty, false);
			void Status()
			{
				int count = LobbyRulesFeature.Count;
				status.SetText(ModRows.Raw((LobbyRulesFeature.Editable ? L("values.host", "You are the host: changes reach every player.") : L("values.readonly", "The host's values (read only)."))
					+ " " + (count == 0 ? L("values.none", "Nothing is changed.") : LF("values.changed", "{0} value(s) changed.", count))
					+ " " + L("values.onlyAll", "They are used only when every player has this mod.")));
			}
			try
			{
				if (valuesTab == 0) BuildUnits(w, widgets, refreshers);
				else if (valuesTab == 1) BuildBuildings(w, widgets, refreshers);
				else BuildTechnologies(w, widgets, refreshers);
			}
			catch (Exception e) { Debug.LogError("[Mods] game values rows: " + e); }
			void Editable()
			{
				bool editable = LobbyRulesFeature.Editable;
				for (int i = 0; i < widgets.Count; i++)
					if (widgets[i] != null) widgets[i].Interactable = editable;
				Status();
			}
			void Values()
			{
				for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
				Status();
			}
			Editable();
			Action editableAction = Editable, valuesAction = Values;
			ModLobby.Changed += editableAction;
			ModLobby.FrozenChanged += editableAction;
			LobbyRulesFeature.ValuesChanged += valuesAction;
			w.Unbind.Add(() =>
			{
				ModLobby.Changed -= editableAction;
				ModLobby.FrozenChanged -= editableAction;
				LobbyRulesFeature.ValuesChanged -= valuesAction;
			});
		}

		/// <summary>One of the two on/off ticks in its part of the row, with its description as a tooltip.</summary>
		private static void Switch(ModWindow w, RectTransform row, LobbyRule<bool> rule, float from, float to, float left, float right)
		{
			Toggle tick = null;
			tick = ModRows.Tick(w.Body, row, rule.Title, rule.Description, from, to, left, right, value =>
			{
				if (value != rule.Live && !rule.TrySet(value)) tick.Value = rule.Live; // refused: back to the host's value
			});
			if (tick == null) return;
			void Refresh()
			{
				tick.Value = rule.Live;
				tick.Interactable = rule.Editable;
			}
			Refresh();
			Action refresh = Refresh;
			ModUi.Bind(w, () => rule.ValueChanged += refresh, () => rule.ValueChanged -= refresh);
			ModUi.Bind(w, () => ModLobby.Changed += refresh, () => ModLobby.Changed -= refresh);
			ModUi.Bind(w, () => ModLobby.FrozenChanged += refresh, () => ModLobby.FrozenChanged -= refresh);
		}

		/// <summary>A section heading (a full-width button); true when it is the open one (one at a time, so the list stays short).</summary>
		private static bool Section(ModWindow w, string key, string title)
		{
			bool isOpen = valuesSection == key;
			ModRows.Bar(w.Body, (isOpen ? "- " : "+ ") + title, () =>
			{
				valuesSection = isOpen ? null : key;
				w.Rebuild();
			});
			return isOpen;
		}

		private static void BuildUnits(ModWindow w, List<AbstractSettingInterface> widgets, List<Action> refreshers)
		{
			UnitStats asset = UnitStatsAsset();
			if (asset == null)
			{
				ModRows.Info(w.Body, "The unit values are not loaded yet.", false);
				return;
			}
			List<(int id, string name)> civs = new List<(int, string)> { (-1, L("values.everyCiv", "Every civilization")) };
			for (int c = 0; c <= 4; c++)
			{
				Civilization civ = (Civilization)c;
				civs.Add((c, ModTexts.Game("civilization." + civ + ".name", Nice(civ.ToString()))));
			}
			IReadOnlyList<ModCivilization> modCivs = ModCivilizations.All;
			for (int i = 0; i < modCivs.Count; i++) civs.Add((modCivs[i].Id, modCivs[i].Name));
			for (int i = 0; i < civs.Count; i++)
			{
				int civ = civs[i].id;
				if (!Section(w, "civ:" + civ, civs[i].name)) continue;
				// the host's number: another computer may number a mod civilization differently
				int number = civ >= 0 ? CivilizationTable.Number(civ) : -1;
				string civKey = (number == -1 && civ >= 0 ? civ : number).ToString(System.Globalization.CultureInfo.InvariantCulture);
				for (int u = 0; u < 10; u++)
				{
					Unit.Type unit = (Unit.Type)u;
					ModRows.Heading(w.Body, ModTexts.Game("unit." + unit + ".name", Nice(unit.ToString())), 24f, ModRows.Gold);
					bool ranged = asset[unit].rangedOpt.hasValue;
					for (int s = 0; s < LobbyRulesFeature.UnitStatNames.Length; s++)
					{
						string stat = LobbyRulesFeature.UnitStatNames[s];
						if ((stat == "Range" || stat == "MissChance") && !ranged) continue;
						bool percent = stat == "Parry" || stat == "BlockArrow" || stat == "MissChance";
						string key = "u." + civKey + "." + u + "." + stat;
						string all = "u.-1." + u + "." + stat;
						int game = LobbyRulesFeature.UnitBase(asset, civ, unit, stat);
						Func<int> baseValue = civ >= 0
							? (Func<int>)(() => LobbyRulesFeature.Get(all) ?? LobbyRulesFeature.UnitBase(asset, civ, unit, stat))
							: () => LobbyRulesFeature.UnitBase(asset, -1, unit, stat);
						ValueRow(w, WithGame(L("stat." + stat, StatTitles[s]) + (percent ? " %" : string.Empty), game), key, baseValue, percent ? 5 : 1, 0,
							percent ? 100 : 99, widgets, refreshers);
					}
				}
			}
		}

		private static void BuildBuildings(ModWindow w, List<AbstractSettingInterface> widgets, List<Action> refreshers)
		{
			foreach (BuildingTypeName building in Enum.GetValues(typeof(BuildingTypeName)))
			{
				if (!Section(w, "b:" + (int)building, ModTexts.Game("building." + building + ".name", Nice(building.ToString())))) continue;
				BuildingValues? found = ModBalance.DefaultBuilding(building);
				if (!found.HasValue)
				{
					ModRows.Info(w.Body, L("values.buildingNotLoaded", "This building's values are not loaded yet."), false);
					continue;
				}
				BuildingValues d = found.Value;
				string prefix = "b." + (int)building + ".";
				ValueRow(w, WithGame(L("values.health", "Health"), d.Health), prefix + "Health", () => d.Health, 1, 1, 999, widgets, refreshers);
				if (d.IsTower)
				{
					ValueRow(w, WithGame(L("values.towerRange", "Tower range"), d.Tower.value.range), prefix + "TowerRange", () => d.Tower.value.range, 1, 1, 99, widgets, refreshers);
					ValueRow(w, WithGame(L("values.towerPeriod", "Tower period"), d.Tower.value.period), prefix + "TowerPeriod", () => d.Tower.value.period, 1, 1, 999, widgets, refreshers);
				}
				for (int r = 0; r < LobbyRulesFeature.ResourceNames.Length; r++)
				{
					int cost = d.Cost[(Resource)r];
					ValueRow(w, WithGame(Cost(LobbyRulesFeature.ResourceNames[r]), cost), prefix + LobbyRulesFeature.ResourceNames[r],
						() => cost, 1, 0, 99, widgets, refreshers);
				}
			}
		}

		private static void BuildTechnologies(ModWindow w, List<AbstractSettingInterface> widgets, List<Action> refreshers)
		{
			foreach (TechnologyName technology in Enum.GetValues(typeof(TechnologyName)))
			{
				if (!Section(w, "t:" + (int)technology, ModTexts.Game("technology." + technology + ".name", Nice(technology.ToString())))) continue;
				ResourceAmount? found = ModBalance.DefaultTechnologyCost(technology);
				if (!found.HasValue)
				{
					ModRows.Info(w.Body, L("values.techNotLoaded", "This technology's cost is not loaded yet."), false);
					continue;
				}
				ResourceAmount d = found.Value;
				for (int r = 0; r < LobbyRulesFeature.ResourceNames.Length; r++)
				{
					int cost = d[(Resource)r];
					ValueRow(w, WithGame(Cost(LobbyRulesFeature.ResourceNames[r]), cost),
						"t." + (int)technology + "." + LobbyRulesFeature.ResourceNames[r], () => cost, 1, 0, 99, widgets, refreshers);
				}
			}
		}

		/// <summary>One value: the host's, or the base when the host did not change it; setting it back to the base removes it.</summary>
		private static void ValueRow(ModWindow w, string title, string key, Func<int> baseValue, int step, int min, int max,
			List<AbstractSettingInterface> widgets, List<Action> refreshers)
		{
			AbstractSettingInterface widget = ModRows.Slider(w.Body, title, min, max, step,
				() => LobbyRulesFeature.Get(key) ?? baseValue(),
				v =>
				{
					int b = baseValue();
					if (LobbyRulesFeature.Get(key) == null && v == b) return true; // nothing to store
					return LobbyRulesFeature.Set(key, v == b ? (int?)null : v);
				}, out Action refresh);
			if (widget == null) return;
			widgets.Add(widget);
			refreshers.Add(refresh);
		}

		private static UnitStats UnitStatsAsset()
		{
			if (unitStats != null) return unitStats;
			UnitStats[] all = Resources.FindObjectsOfTypeAll<UnitStats>();
			return unitStats = all.Length > 0 ? all[0] : null;
		}

		/// <summary>"ARCHERY_RANGE" -> "Archery range".</summary>
		public static string Nice(string name)
		{
			StringBuilder sb = new StringBuilder(name.Length);
			for (int i = 0; i < name.Length; i++)
			{
				char ch = name[i];
				if (ch == '_')
				{
					sb.Append(' ');
					continue;
				}
				if (i > 0 && char.IsUpper(ch) && char.IsLower(name[i - 1])) sb.Append(' ');
				sb.Append(sb.Length == 0 ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch));
			}
			return sb.ToString();
		}
	}
}
