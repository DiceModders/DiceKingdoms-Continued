using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Meta;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Upkeep 1.0.3 (DiceKingdoms-Upkeep\src\Upkeep.cs + Choices.cs), lock-step identical to the mod:
	/// <list type="bullet">
	/// <item>Disasters phase, inside the game's food upkeep (Starvation.Execute): guard towers (also upgraded) eat <c>upkeep.towerFood</c> food,
	/// lighthouses use <c>upkeep.lighthouseCost</c> wood when wood &gt;= stone else stone, in grid.Buildings order (building id order); before
	/// the houses eat when the player's flags say "towers first" (Starvation's first step), after them otherwise (after that first step).
	/// Unpaid ones get DisasterAffectBuilding(Starvation) (the game's hungry state). Once per island per turn.</item>
	/// <item>Combat of the same turn: unpaid towers' range = 0 in the CombatGrid tower list (after the cooldown draw, as the mod wrote in place).</item>
	/// <item>Harvest: unpaid lighthouses give no fish bonus (HasModifier false unless a paid source covers the building).</item>
	/// <item>Cathedral offering = mod build action 0: <c>upkeep.offerGold</c> gold, the Cathedral's culture doubled at the next harvest.</item>
	/// <item>Choices: member value <c>v.upkeep.c</c> = <c>from|flags|before</c> (flags: pay towers, pay lighthouses, towers first); flags count
	/// from turn <c>from</c>, earlier turns use <c>before</c>; published at match start (from 0) and on a change (from turn + 1). AI / no value: "110".</item>
	/// </list>
	/// Active = feature on &amp;&amp; <c>upkeep.on</c> (frozen) &amp;&amp; match running. Off: every hook returns at once (no allocation).
	/// </summary>
	public static class UpkeepFeature
	{
		public const string ChoiceKey = "upkeep.c";
		public const string DefaultFlags = "110";

		private sealed class IslandState
		{
			public int Turn = -1;
			public readonly HashSet<int> Towers = new HashSet<int>();
			public readonly HashSet<int> Lights = new HashSet<int>();
			public int OfferTurn = -1;
			public readonly HashSet<int> Offered = new HashSet<int>();
		}

		private static readonly Dictionary<IslandGrid, IslandState> states = new Dictionary<IslandGrid, IslandState>();
		private static readonly List<Building.Id> unpaidBuffer = new List<Building.Id>();
		private static readonly HashSet<long> silentBuffer = new HashSet<long>();
		private static KnownRules.UpkeepSet rules;
		private static bool installed;

		// the harvest being computed: from HarvestPhase.Reset (before any yield) to the disasters phase
		private static bool harvest;
		private static int harvestTurn;

		public static KnownRules.UpkeepSet Rules => rules;

		/// <summary>Upkeep.On: the feature's switch, the frozen rule and a running match.</summary>
		public static bool On => rules != null && ModFeatures.Upkeep.IsOn && rules.On.Value && ModLobby.MatchRunning;

		public static int TowerFood => rules != null ? rules.TowerFood.Value : 1;
		public static int LighthouseCost => rules != null ? rules.LighthouseCost.Value : 1;
		public static int OfferGold => rules != null ? rules.OfferGold.Value : 4;

		/// <summary>Raised after a charge, an offering or a choice change (the window redraws).</summary>
		public static event Action Changed;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.Upkeep, "upkeep");
			rules = KnownRules.RegisterUpkeep();
			ModBuildActions.Register(ModBuildActions.UpkeepOffering, "Upkeep (Cathedral offering)", Offer);
			ModMatch.PhaseEntered += phase => { if (phase == MatchPhase.Disasters) harvest = false; };
			ModMatch.Started += Clear;
			ModMatch.Ended += Clear;
			ModMatch.Started += () => PublishChoices(true);
			ModFeatures.Upkeep.MarkAvailable();
		}

		private static void Clear()
		{
			states.Clear();
			harvest = false;
		}

		private static IslandState StateOf(IslandGrid grid)
		{
			if (!states.TryGetValue(grid, out IslandState s)) states[grid] = s = new IslandState();
			return s;
		}

		private static bool TryState(IslandGrid grid, out IslandState state)
		{
			state = null;
			return grid != null && states.TryGetValue(grid, out state);
		}

		// ------------------------------------------------------------------ choices (Choices.cs)

		private static ModSettings Settings => SettingSets.Instance != null ? SettingSets.Instance.modSettings : null;

		public static string OwnFlags
		{
			get
			{
				ModSettings s = Settings;
				bool towers = s == null || s.upkeepPayTowers.Value, lights = s == null || s.upkeepPayLighthouses.Value, first = s != null && s.upkeepTowersFirst.Value;
				return (towers ? "1" : "0") + (lights ? "1" : "0") + (first ? "1" : "0");
			}
		}

		private static ulong LocalId => Player.LocalPlayer != null ? Player.LocalPlayer.InitialOwnerId : 0UL;

		/// <summary>At the start of a match the choices count at once, later from the next turn.</summary>
		public static void PublishChoices(bool matchStart = false)
		{
			int turn = ModMatch.Turn;
			string own = OwnFlags;
			string now = matchStart ? own : Effective(PlayerValues.Get(LocalId, ChoiceKey), turn);
			int from = matchStart ? 0 : turn + 1;
			PlayerValues.Set(ChoiceKey, from.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + own + "|" + now);
		}

		/// <summary>A choice changed in the window (the mod's SettingChanged): saved; published while a match runs.</summary>
		public static void SetChoice(SettingSet.Setting<bool> setting, bool value)
		{
			if (setting == null || setting.Value == value) return;
			setting.Value = value;
			SettingSets.Instance?.Save();
			if (ModLobby.MatchRunning) PublishChoices();
			ModEvents.Raise(Changed, "UpkeepFeature.Changed");
		}

		/// <summary>The flags of <paramref name="player"/> that count in <paramref name="turn"/>.</summary>
		public static string FlagsOf(Player player, int turn)
		{
			if (player == null || player.IsAI) return DefaultFlags;
			return Effective(PlayerValues.Get(player.InitialOwnerId, ChoiceKey), turn);
		}

		/// <summary>Choices.Effective: the flags of a published value that count in <paramref name="turn"/>.</summary>
		public static string Effective(string value, int turn)
		{
			if (string.IsNullOrEmpty(value)) return DefaultFlags;
			string[] p = value.Split('|');
			if (p.Length != 3 || !int.TryParse(p[0], out int from) || p[1].Length != 3 || p[2].Length != 3) return DefaultFlags;
			return turn >= from ? p[1] : p[2];
		}

		// ------------------------------------------------------------------ disasters phase (Starvation)

		/// <summary>
		/// Starvation.Execute before its first step. Returns the flags to charge AFTER the houses ate
		/// (non-null), or null when nothing is left to do (off, or charged now because the towers eat first).
		/// </summary>
		public static string BeforeStarvation(GameState game, DisasterOccurrence occurrence, Disaster hungry, out int turn)
		{
			turn = 0;
			if (!On || game == null || occurrence == null) return null;
			try
			{
				Player target = occurrence.Target;
				if (target == null) return null;
				Island island = game.Island(target);
				if (island == null) return null;
				turn = game.TurnCounter;
				string flags = FlagsOf(target, turn);
				if (flags[2] == '1')
				{
					Charge(island, flags, hungry, turn);
					return null;
				}
				return flags;
			}
			catch (Exception e)
			{
				Debug.LogError("[Mods] upkeep (before food upkeep): " + e);
				return null;
			}
		}

		/// <summary>Starvation.Execute after its first step (the houses ate).</summary>
		public static void AfterStarvation(GameState game, DisasterOccurrence occurrence, Disaster hungry, string flags, int turn)
		{
			if (flags == null) return;
			try
			{
				Island island = game.Island(occurrence.Target);
				if (island != null) Charge(island, flags, hungry, turn);
			}
			catch (Exception e) { Debug.LogError("[Mods] upkeep (after food upkeep): " + e); }
		}

		private static void Charge(Island island, string flags, Disaster hungry, int turn)
		{
			IslandGrid grid = island.grid;
			Statistics stats = island.statistics;
			if (grid == null || stats == null) return;
			IslandState state = StateOf(grid);
			if (state.Turn == turn) return;
			state.Turn = turn;
			state.Towers.Clear();
			state.Lights.Clear();

			ResourceAmount stored = stats.Storage.stored;
			int food = stored.food, wood = stored.wood, stone = stored.stone;
			int usedFood = 0, usedWood = 0, usedStone = 0;
			bool payTowers = flags[0] == '1', payLights = flags[1] == '1';
			List<Building.Id> unpaid = unpaidBuffer;
			unpaid.Clear();
			int towerFood = TowerFood, lighthouseCost = LighthouseCost;
			foreach (Building b in grid.Buildings)
			{
				BuildingTypeName name = b.type.name;
				Building.Id id = b.id;
				if (name == BuildingTypeName.GUARD_TOWER || name == BuildingTypeName.GUARD_TOWER_UP)
				{
					if (payTowers && food - usedFood >= towerFood) usedFood += towerFood;
					else
					{
						state.Towers.Add(id.value);
						unpaid.Add(id);
					}
				}
				else if (name == BuildingTypeName.LIGHTHOUSE)
				{
					int w = wood - usedWood, s = stone - usedStone;
					if (payLights && Math.Max(w, s) >= lighthouseCost)
					{
						if (w >= s) usedWood += lighthouseCost;
						else usedStone += lighthouseCost;
					}
					else
					{
						state.Lights.Add(id.value);
						unpaid.Add(id);
					}
				}
			}
			if (usedFood + usedWood + usedStone > 0)
			{
				ResourceAmount cost = default;
				cost.food = usedFood;
				cost.wood = usedWood;
				cost.stone = usedStone;
				stats.RemoveResource(cost);
			}
			if (hungry != null)
			{
				for (int i = 0; i < unpaid.Count; i++) grid.DisasterAffectBuilding(hungry, unpaid[i]);
			}
			if (unpaid.Count > 0 || usedFood + usedWood + usedStone > 0)
				DevLog.Info($"[Mods] upkeep turn {turn}: {island.Owner?.UserName} paid {usedFood} food, {usedWood} wood, {usedStone} stone; unpaid: {state.Towers.Count} guard tower(s), {state.Lights.Count} lighthouse(s)");
			unpaid.Clear();
			ModEvents.Raise(Changed, "UpkeepFeature.Changed");
		}

		// ------------------------------------------------------------------ combat (CombatGrid.Init postfix)

		/// <summary>After CombatGrid.Init made the tower list: unpaid towers of this turn get range 0 (no target is ever in range).</summary>
		public static void SilenceTowers(IslandGrid grid, List<Tower> towers)
		{
			if (!On || towers == null || !TryState(grid, out IslandState state) || state.Turn != ModMatch.Turn || state.Towers.Count + state.Lights.Count == 0) return;
			HashSet<long> silent = silentBuffer;
			silent.Clear();
			foreach (Building b in grid.Buildings)
			{
				int id = b.id.value;
				if (!state.Towers.Contains(id) && !state.Lights.Contains(id)) continue;
				BuildingType.Tower? tower = b.type.tower;
				if (!tower.HasValue) continue;
				int2 at = b.transform.TransformCombat(tower.Value.combatGridOffset);
				silent.Add(Key(at.x, at.y));
			}
			if (silent.Count == 0) return;
			int done = 0;
			for (int i = 0; i < towers.Count; i++)
			{
				Tower t = towers[i];
				if (!silent.Contains(Key(t.position.x, t.position.y))) continue;
				towers[i] = t.WithRange(0);
				done++;
			}
			DevLog.Info($"[Mods] upkeep turn {state.Turn}: {done} of {silent.Count} unpaid tower(s) silent in this combat");
			silent.Clear();
		}

		private static long Key(int x, int y) => ((long)x << 32) | (uint)y;

		// ------------------------------------------------------------------ harvest

		/// <summary>BuildingTypeApplyModifierInRange.HasModifier postfix: an unpaid lighthouse gives no fish bonus.</summary>
		public static bool ModifierAllowed(Island island, Building building)
		{
			if (!On || island == null || !TryState(island.grid, out IslandState state) || state.Lights.Count == 0) return true;
			int paidIn = harvest ? harvestTurn - 1 : ModMatch.Turn;
			if (state.Turn != paidIn) return true;
			foreach (Building b in island.grid.Buildings)
			{
				if (state.Lights.Contains(b.id.value)) continue;
				if (b.type is BuildingTypeApplyModifierInRange range && range.Affects(b, building)) return true;
			}
			return false;
		}

		/// <summary>HarvestPhase.Reset prefix: the harvest begins (every computer), before the game computes any yield.</summary>
		public static void HarvestStarting(GameState game)
		{
			if (!On || game == null || game.TurnCounter <= 0) return;
			harvest = true;
			harvestTurn = game.TurnCounter;
		}

		private static bool Doubled(Island island, Building building)
		{
			if (!TryState(island.grid, out IslandState state) || state.Offered.Count == 0) return false;
			int h = harvest ? harvestTurn : ModMatch.Turn + 1;
			return state.OfferTurn == h && state.Offered.Contains(building.id.value);
		}

		/// <summary>BuildingTypeProducerAmplifier.Yield postfix: an offered Cathedral's culture x2.</summary>
		public static ResourceAmount AdjustYield(Island island, Building building, ResourceAmount yield)
		{
			if (!On || island == null || !Doubled(island, building)) return yield;
			yield.culture *= 2;
			return yield;
		}

		/// <summary>AverageFactor postfix (the harvest screen's Cathedral line): worked out again from the doubled yields. Null = unchanged.</summary>
		public static float? AdjustAverageFactor(BuildingTypeProducerAmplifier type, Island island, Building[] buildings)
		{
			if (!On || island == null || buildings == null || buildings.Length == 0 || type.name != BuildingTypeName.CATHEDRAL) return null;
			bool any = false;
			for (int i = 0; i < buildings.Length; i++)
			{
				if (Doubled(island, buildings[i]))
				{
					any = true;
					break;
				}
			}
			if (!any) return null;
			int count = type.AmplifiedCount(island);
			if (count <= 0) return null;
			float sum = 0;
			for (int i = 0; i < buildings.Length; i++) sum += type.Yield(island, buildings[i]).culture;
			return sum / buildings.Length / count;
		}

		// ------------------------------------------------------------------ the offering (build action 0)

		private static bool Offer(BuildData data, int cathedral)
		{
			if (!On) return false;
			Island island = data.Island;
			Statistics stats = island != null ? island.statistics : null;
			IslandGrid grid = island != null ? island.grid : null;
			GameState game = data.GameState;
			if (stats == null || grid == null || game == null) return false;
			int h = game.TurnCounter + 1;
			IslandState state = StateOf(grid);
			if (state.OfferTurn != h)
			{
				state.OfferTurn = h;
				state.Offered.Clear();
			}
			if (state.Offered.Contains(cathedral)) return false;
			bool found = false;
			foreach (Building b in grid.Buildings)
			{
				if (b.id.value == cathedral && b.type.name == BuildingTypeName.CATHEDRAL)
				{
					found = true;
					break;
				}
			}
			int gold = OfferGold;
			if (!found || stats.Storage.stored.gold < gold) return false;
			ResourceAmount cost = default;
			cost.gold = gold;
			stats.RemoveResource(cost);
			state.Offered.Add(cathedral);
			DevLog.Info($"[Mods] upkeep turn {h - 1}: {island.Owner?.UserName} offered {gold} gold at a Cathedral (culture doubled at the next harvest)");
			ModEvents.Raise(Changed, "UpkeepFeature.Changed");
			return true;
		}

		/// <summary>Plans one offering per Cathedral (the game drops the ones that cannot be paid). Returns how many were made.</summary>
		public static int PlanOfferings(BuildData data)
		{
			if (data == null || ModMatch.Phase != MatchPhase.Build) return 0;
			int made = 0;
			List<int> list = Cathedrals(data.Island);
			for (int i = 0; i < list.Count; i++)
				if (ModBuildActions.Plan(data, ModBuildActions.UpkeepOffering, list[i])) made++;
			return made;
		}

		// ------------------------------------------------------------------ for the window

		public static (int towers, int lights, bool now) Unpaid(Island island) =>
			island != null && TryState(island.grid, out IslandState s) ? (s.Towers.Count, s.Lights.Count, s.Turn == ModMatch.Turn) : (0, 0, false);

		private static readonly List<int> cathedralBuffer = new List<int>();

		/// <summary>The Cathedrals on the island (building id values; a shared list, read it at once).</summary>
		public static List<int> Cathedrals(Island island)
		{
			cathedralBuffer.Clear();
			if (island == null || island.grid == null) return cathedralBuffer;
			foreach (Building b in island.grid.Buildings)
				if (b.type.name == BuildingTypeName.CATHEDRAL) cathedralBuffer.Add(b.id.value);
			return cathedralBuffer;
		}

		public static int OfferedForNextHarvest(Island island) =>
			island != null && TryState(island.grid, out IslandState s) && s.OfferTurn == ModMatch.Turn + 1 ? s.Offered.Count : 0;
	}
}
