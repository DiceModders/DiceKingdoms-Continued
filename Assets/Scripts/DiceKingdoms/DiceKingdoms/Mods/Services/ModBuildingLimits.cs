using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// How many buildings of one kind an island may have, lock-step identical to ModCore 1.3.1 <c>BuildingLimits</c>.
	/// LimitOf(type) = the limits source (the Building limits feature) for the type's BASE building, else the suggested limit (a building feature's,
	/// optionally only while its rule is on for everybody); 0 = no limit, the default of every building. An upgraded building (the upgraded Guard
	/// Tower) counts with its base building (map from the game's ReplaceBuildings technologies).
	/// <para>Where the original mod checks (<c>BuildData.CanBuildType</c> is called only by <c>DoAction</c>, PLACE_BUILDING and
	/// PLACE_BUILDING_BULK; ModCore's postfix there is the lock-step check), the rebuild calls <see cref="AllowsPlacing"/> right after CanBuildType in
	/// DoAction; the wall group check of ModCore's <c>PlaceBuildingBulk</c> prefix is <see cref="AllowsBulk"/> in BuildData.PlaceBuildingBulk (planning
	/// only: the other computers never get a refused group). Screen only: OnPlace's keep-placing, the wall placer, greyed build bar buttons and the
	/// "On this island: n of m" tooltip line.</para>
	/// With no source and no suggestion every check is one null / count test.
	/// </summary>
	public static class ModBuildingLimits
	{
		private static readonly Dictionary<int, int> suggested = new Dictionary<int, int>();
		private static readonly Dictionary<int, LobbyRule<bool>> suggestedWhile = new Dictionary<int, LobbyRule<bool>>();
		private static Func<BuildingTypeName, int?> source;
		private static Dictionary<int, int> upgrades; // upgraded building -> base building

		// screen counts: every kind counted once per island change (IslandGrid.changeVersion), never per frame
		private static IslandGrid countedGrid;
		private static int countedVersion = -1;
		private static int[] counted = new int[32];

		/// <summary>Raised when the source or a suggestion changed (the build bar redraws).</summary>
		public static event Action Changed;

		/// <summary>Something can limit a building at all.</summary>
		public static bool Any => source != null || suggested.Count > 0 || islandSources.Length > 0;

		// ------------------------------------------------------------------ island limits (ModCore 1.3.3 AddIslandLimits / LimitOn)

		private sealed class IslandSource
		{
			public string Owner;
			public Func<Island, BuildingTypeName, int> Limits;
			public Func<BuildingTypeName, bool> Owns;
			public Func<string> LockedText;
		}

		private static readonly Dictionary<string, IslandSource> islandSourcesByOwner = new Dictionary<string, IslandSource>(StringComparer.Ordinal);
		private static IslandSource[] islandSources = new IslandSource[0];

		/// <summary>
		/// Limits that depend on the island (Technology limits: its learnt technologies): <paramref name="limits"/> gets the island and a BASE building
		/// and gives its limit there (0 = none); combined with <see cref="LimitOf"/> and every other island source, the stricter (smallest non-zero)
		/// wins. <paramref name="owns"/> (optional): a base building this source OWNS - for it the building limits value / suggested limit
		/// (<see cref="LimitOf"/>) is ignored and only the island sources count (Technology limits: a building with at least one pair).
		/// One source per <paramref name="owner"/>; null removes it. <paramref name="lockedText"/>: the line a building limits row of an owned building
		/// shows ("Set by Technology limits", in the game's language).
		/// </summary>
		public static void AddIslandLimits(string owner, Func<Island, BuildingTypeName, int> limits, Func<BuildingTypeName, bool> owns = null,
			Func<string> lockedText = null)
		{
			owner ??= "?";
			if (limits != null) islandSourcesByOwner[owner] = new IslandSource { Owner = owner, Limits = limits, Owns = owns, LockedText = lockedText };
			else islandSourcesByOwner.Remove(owner);
			islandSources = new List<IslandSource>(islandSourcesByOwner.Values).ToArray();
			ModEvents.Raise(Changed, "ModBuildingLimits.Changed");
		}

		/// <summary>Why a building limits value is not used for <paramref name="type"/> ("Set by Technology limits"), or null when it is used.</summary>
		public static string LockedTextOf(BuildingTypeName type)
		{
			IslandSource s = OwningSource(type);
			if (s == null) return null;
			string text = null;
			try { text = s.LockedText?.Invoke(); }
			catch (Exception e) { Debug.LogError("[Mods] buildings: locked text failed: " + e.Message); }
			return string.IsNullOrEmpty(text) ? "Set by " + s.Owner : text;
		}

		/// <summary>The owner of the island source that owns <paramref name="type"/>'s base building now, or null.</summary>
		public static string OwnerOf(BuildingTypeName type) => OwningSource(type)?.Owner;

		private static IslandSource OwningSource(BuildingTypeName type)
		{
			IslandSource[] sources = islandSources;
			if (sources.Length == 0) return null;
			BuildingTypeName baseType = BaseOf(type);
			for (int i = 0; i < sources.Length; i++)
			{
				Func<BuildingTypeName, bool> owns = sources[i].Owns;
				if (owns == null) continue;
				bool yes = false;
				try { yes = owns(baseType); }
				catch (Exception e) { Debug.LogError("[Mods] buildings: an island limits owner check failed: " + e.Message); }
				if (yes) return sources[i];
			}
			return null;
		}

		/// <summary>An island source's values changed (Technology limits pairs): the build bar and the building limits window redraw.</summary>
		public static void RaiseChanged() => ModEvents.Raise(Changed, "ModBuildingLimits.Changed");

		/// <summary>
		/// The limit in force for <paramref name="type"/> (an upgraded building: its base building's) on <paramref name="island"/>: the stricter of
		/// <see cref="LimitOf"/> (skipped when an island source owns the building) and every island source. 0 = no limit. This is the limit checked.
		/// </summary>
		public static int LimitOn(Island island, BuildingTypeName type)
		{
			if (!Any) return 0;
			BuildingTypeName baseType = BaseOf(type);
			IslandSource[] sources = islandSources;
			int limit = sources.Length > 0 && OwnerOf(baseType) != null ? 0 : LimitOf(baseType);
			if (island == null || sources.Length == 0) return limit;
			for (int i = 0; i < sources.Length; i++)
			{
				int value = 0;
				try { value = sources[i].Limits(island, baseType); }
				catch (Exception e) { Debug.LogError("[Mods] buildings: an island limits source failed: " + e.Message); }
				if (value > 0 && (limit <= 0 || value < limit)) limit = value;
			}
			return limit;
		}

		/// <summary>A building feature suggests at most <paramref name="limit"/> of its building per island, optionally only while <paramref name="rule"/> is on for everybody.</summary>
		public static void SuggestLimit(BuildingTypeName type, int limit, LobbyRule<bool> rule = null)
		{
			suggested[(int)type] = Math.Max(0, limit);
			if (rule != null) suggestedWhile[(int)type] = rule; else suggestedWhile.Remove((int)type);
			ModEvents.Raise(Changed, "ModBuildingLimits.Changed");
		}

		public static int SuggestedLimit(BuildingTypeName type) => suggested.TryGetValue((int)type, out int limit) ? limit : 0;

		// ModCore 1.3.2 SuggestedNow: rule.Value && EveryoneHas(rule); during a match decided once (first use) and kept until the decisions are
		// cleared at match start / end (ClearFrozen), like every other rule gate.
		private static readonly Dictionary<int, bool> suggestedFrozen = new Dictionary<int, bool>();

		private static int SuggestedNow(BuildingTypeName type)
		{
			int limit = SuggestedLimit(type);
			if (limit <= 0 || !suggestedWhile.TryGetValue((int)type, out LobbyRule<bool> rule)) return limit;
			if (!ModLobby.MatchRunning)
			{
				suggestedFrozen.Remove((int)type);
				return rule.Value && LobbyRules.EveryoneHas(rule) ? limit : 0;
			}
			if (!suggestedFrozen.TryGetValue((int)type, out bool on))
				suggestedFrozen[(int)type] = on = rule.Value && LobbyRules.EveryoneHas(rule);
			return on ? limit : 0;
		}

		/// <summary>Forgets the per-match decisions (ModCore 1.3.2 ClearMatchDecisions: match start and end).</summary>
		internal static void ClearFrozen() => suggestedFrozen.Clear();

		/// <summary>Where the limits come from instead of the suggested ones (null answer = the suggested one). One source; a second call replaces it.</summary>
		public static void SetSource(Func<BuildingTypeName, int?> limits)
		{
			source = limits;
			ModEvents.Raise(Changed, "ModBuildingLimits.Changed");
		}

		/// <summary>The limit per island in force for <paramref name="type"/> (an upgraded building: its base building's). 0 = no limit.</summary>
		public static int LimitOf(BuildingTypeName type)
		{
			if (!Any) return 0;
			BuildingTypeName baseType = BaseOf(type);
			int? value = null;
			try { value = source?.Invoke(baseType); }
			catch (Exception e) { Debug.LogError("[Mods] buildings: the limits source failed: " + e.Message); }
			return Math.Max(0, value ?? SuggestedNow(baseType));
		}

		/// <summary>The base building of an upgraded one, else the type itself.</summary>
		public static BuildingTypeName BaseOf(BuildingTypeName type)
		{
			Dictionary<int, int> map = Upgrades();
			return map != null && map.TryGetValue((int)type, out int b) ? (BuildingTypeName)b : type;
		}

		/// <summary>Buildings of the base kind on the island, counted afresh (the lock-step check needs the exact number).</summary>
		public static int Count(IslandGrid grid, BuildingTypeName baseType)
		{
			if (grid == null) return 0;
			Dictionary<int, int> map = Upgrades();
			int n = 0, want = (int)baseType;
			foreach (Building building in grid.Buildings)
			{
				BuildingType t = building.type;
				if (t == null) continue;
				int name = (int)t.name;
				if (map != null && map.TryGetValue(name, out int b)) name = b;
				if (name == want) n++;
			}
			return n;
		}

		// ------------------------------------------------------------------ lock-step checks

		/// <summary>
		/// BuildData.DoAction, after CanBuildType said yes: false when the island already has its limit of this kind (ModCore's CanBuildType
		/// postfix, with <see cref="LimitOn"/>: the island's own limit, so a technology learnt earlier in the same replay already counts).
		/// </summary>
		public static bool AllowsPlacing(Island island, BuildingType type)
		{
			if (!Any || type == null) return true;
			int limit = LimitOn(island, type.name);
			return limit <= 0 || Count(island != null ? island.grid : null, BaseOf(type.name)) < limit;
		}

		/// <summary>BuildData.PlaceBuildingBulk (planning): a wall group that would go over the limit is refused (ModCore's PlaceBuildingBulk prefix).</summary>
		public static bool AllowsBulk(Island island, Building[] buildings)
		{
			if (!Any || buildings == null || buildings.Length == 0) return true;
			BuildingType type = buildings[0].type;
			if (type == null) return true;
			int limit = LimitOn(island, type.name);
			return limit <= 0 || Count(island != null ? island.grid : null, BaseOf(type.name)) + buildings.Length <= limit;
		}

		/// <summary>
		/// Satanism has just turned a house into a Sorcerer Tower (ModCore 1.3.3: postfix on the iterator's step to state 3): over the island's limit,
		/// random Sorcerer Towers burn (as a player burns one: remains stay) until it fits. The host logs one line per burnt tower.
		/// <paramref name="random"/>: a copy of the disaster's own random after its GetRandomHouse draw, the same on every computer; not used after this.
		/// </summary>
		public static void AfterSatanism(GameState gameState, Island island, Unity.Mathematics.Random random)
		{
			int burnt = BurnOver(island, BuildingTypeName.SORCERER_TOWER, random.state);
			if (!gameState.IsOwner) return;
			for (; burnt > 0; burnt--) PostBurnt(gameState, island.Owner);
		}

		/// <summary>
		/// Burns random buildings of the kind until the island keeps to its limit; returns how many. Lock-step, identical to ModCore's BurnOver:
		/// candidates sorted by position (x, then y), index = high 32 bits of state * count, then one xorshift step.
		/// </summary>
		internal static int BurnOver(Island island, BuildingTypeName type, uint random)
		{
			IslandGrid grid = island != null ? island.grid : null;
			int limit = LimitOn(island, type);
			if (grid == null || limit <= 0) return 0;
			BuildingTypeName baseType = BaseOf(type);
			List<Unity.Mathematics.int2> found = new List<Unity.Mathematics.int2>();
			foreach (Building building in grid.Buildings)
				if (building.type != null && BaseOf(building.type.name) == baseType) found.Add(building.transform.position);
			found.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
			int burnt = 0;
			for (; found.Count > limit; burnt++)
			{
				int i = (int)((ulong)random * (ulong)found.Count >> 32);
				random ^= random << 13;
				random ^= random >> 17;
				random ^= random << 5;
				grid.RemoveBuilding(Building.Id.OfPosition(found[i]), 0f);
				found.RemoveAt(i);
			}
			return burnt;
		}

		// ModCore texts.json "buildings.limit" and "buildings.towerBurnt", unchanged
		private static TextSet texts;

		private static TextSet Texts => texts ??= TextSet.Parse(@"{
			""buildings.limit"": {
				""en"": ""On this island: {0} of {1}"",
				""de"": ""Auf dieser Insel: {0} von {1}"",
				""fr"": ""Sur cette île : {0} sur {1}"",
				""ru"": ""На этом острове: {0} из {1}"",
				""uk"": ""На цьому острові: {0} з {1}"",
				""zh-CN"": ""本岛：{0} / {1}""
			},
			""buildings.towerBurnt"": {
				""en"": ""Building limit: a Sorcerer Tower of {0} burnt down."",
				""de"": ""Gebäudelimit: Ein Zaubererturm von {0} ist abgebrannt."",
				""fr"": ""Limite de bâtiments : une tour de sorcier de {0} a brûlé."",
				""ru"": ""Лимит зданий: у игрока {0} сгорела колдовская башня."",
				""uk"": ""Ліміт будівель: у гравця {0} згоріла вежа чаклуна."",
				""zh-CN"": ""建筑上限：{0} 的一座术士塔被烧毁了。""
			}
		}", null, "Building limits");

		/// <summary>A line in the game's log (host language; the game sends it to everybody); {0} is the player's coloured name.</summary>
		private static void PostBurnt(GameState gameState, Player owner)
		{
			try
			{
				const string mark = "\u0001";
				string[] parts = Texts.Format("buildings.towerBurnt", mark).Split(new[] { mark }, StringSplitOptions.None);
				List<DiceKingdoms.Interface.ITextElement> elements = new List<DiceKingdoms.Interface.ITextElement>(parts.Length * 2);
				for (int i = 0; i < parts.Length; i++)
				{
					if (i > 0) elements.Add(new DiceKingdoms.Interface.ITextElement.Player { value = owner });
					if (parts[i].Length > 0) elements.Add(new DiceKingdoms.Interface.ITextElement.Raw { value = parts[i] });
				}
				gameState.log.AddMessage(new DiceKingdoms.Interface.StructuredText(elements.ToArray()));
			}
			catch (Exception e) { Debug.LogError("[Mods] buildings (log line): " + e.Message); }
		}

		// ------------------------------------------------------------------ screen

		/// <summary>The kind is at its limit on this island (build bar, keep placing). Counts are cached per island change.</summary>
		public static bool AtLimit(Island island, BuildingType type)
		{
			if (!Any || type == null) return false;
			int limit = LimitOn(island, type.name);
			return limit > 0 && ScreenCount(island != null ? island.grid : null, BaseOf(type.name)) >= limit;
		}

		/// <summary>The wall placer: <paramref name="count"/> more pieces fit (ModCore's CanAffordBulk postfix).</summary>
		public static bool FitsBulk(Island island, BuildingType type, int count)
		{
			if (!Any || type == null) return true;
			int limit = LimitOn(island, type.name);
			return limit <= 0 || ScreenCount(island != null ? island.grid : null, BaseOf(type.name)) + Math.Max(1, count) <= limit;
		}

		/// <summary>"On this island: n of m" for the build bar tooltip, or null without a limit.</summary>
		public static string TooltipLine(Island island, BuildingType type)
		{
			if (!Any || type == null) return null;
			int limit = LimitOn(island, type.name);
			if (limit <= 0) return null;
			return Texts.Format("buildings.limit", ScreenCount(island != null ? island.grid : null, BaseOf(type.name)), limit);
		}

		private static int ScreenCount(IslandGrid grid, BuildingTypeName baseType)
		{
			if (grid == null) return 0;
			if (grid != countedGrid || grid.changeVersion != countedVersion)
			{
				countedGrid = grid;
				countedVersion = grid.changeVersion;
				Array.Clear(counted, 0, counted.Length);
				Dictionary<int, int> map = Upgrades();
				foreach (Building building in grid.Buildings)
				{
					BuildingType t = building.type;
					if (t == null) continue;
					int name = (int)t.name;
					if (map != null && map.TryGetValue(name, out int b)) name = b;
					if (name < 0) continue;
					if (name >= counted.Length) Array.Resize(ref counted, name + 8);
					counted[name]++;
				}
			}
			int i = (int)baseType;
			return i >= 0 && i < counted.Length ? counted[i] : 0;
		}

		// ------------------------------------------------------------------ upgrades

		/// <summary>Upgraded -> base from every ReplaceBuildings technology there is; null until the game data has loaded.</summary>
		private static Dictionary<int, int> Upgrades()
		{
			if (upgrades != null) return upgrades;
			if (!ModHost.IsGameDataLoaded) return null;
			Dictionary<int, int> map = new Dictionary<int, int>();
			foreach (Technologies techs in Resources.FindObjectsOfTypeAll<Technologies>())
			{
				Take(map, techs.upgradeGuardTower);
				Technology[] values = techs.Values;
				if (values != null)
					for (int i = 0; i < values.Length; i++) Take(map, values[i]);
			}
			if (map.Count == 0) return null;
			return upgrades = map;
		}

		private static void Take(Dictionary<int, int> map, Technology technology)
		{
			if (!(technology is ReplaceBuildings replace)) return;
			try
			{
				BuildingTypeName upgraded = replace.Upgraded.name, baseName = replace.Base.name;
				if (upgraded != baseName) map[(int)upgraded] = (int)baseName;
			}
			catch (Exception) { /* a technology whose building types are missing */ }
		}
	}
}
