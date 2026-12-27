using System;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The exact lobby rules of the original mods (keys, kinds, defaults, ranges, steps and the affects-simulation flag are
	/// protocol data: the compatibility tag is key@version). Nothing here is registered by this class: a feature registers its rules only when its
	/// gameplay is built in and bit-identical, because registering publishes the tag and tells original players "the rebuild has this mod".
	/// Registration order within a mod is the mod's own order (it decides the key order in <c>modcore.mods</c>).
	/// </summary>
	public static class KnownRules
	{
		// ---------------------------------------------------------------- LobbyRules 1.0.0 (Plugin.cs:34-38)

		public sealed class LobbyRulesSet
		{
			public LobbyRule<int> IslandGrid;
			public LobbyRule<int> LandSize;
			public EveryoneHasGate Units;
			public EveryoneHasGate Balance;
			public LobbyRule<string> Values;
		}

		/// <summary>Island grid 49..201 step 2 (121+ asks the host first), land 70..110 step 5, unit / building value switches, hidden values text.</summary>
		public static LobbyRulesSet RegisterLobbyRules()
		{
			ModIdentity mod = BuiltInMods.LobbyRules;
			LobbyGroup islands = LobbyGroups.Get("lobbyrules.islands", "Islands");
			LobbyRulesSet set = new LobbyRulesSet
			{
				IslandGrid = LobbyRules.Number(mod, "lobbyrules.islandGrid", "Island grid size", 49, 49, 201, 2,
					"Tiles per side of every island. 49 = the game's islands.").InGroup(islands),
				LandSize = LobbyRules.Number(mod, "lobbyrules.landSize", "Land size %", 100, 70, 110, 5,
					"How much of the island grid is land. 100 = like the game's islands.").InGroup(islands),
				Units = ModGates.Register(mod, "lobbyrules.units", "Edited unit values",
					"The unit values the host set in the Game values window."),
				Balance = ModGates.Register(mod, "lobbyrules.balance", "Edited building values",
					"The building and technology values the host set in the Game values window."),
			};
			set.Values = LobbyRules.Text(mod, "lobbyrules.values", "Game values", "", null, () => false);
			return set;
		}

		// ---------------------------------------------------------------- Upkeep 1.0.3 (Upkeep.cs:54-60)

		public sealed class UpkeepSet
		{
			public LobbyRule<bool> On;
			public LobbyRule<int> TowerFood;
			public LobbyRule<int> LighthouseCost;
			public LobbyRule<int> OfferGold;
		}

		public static UpkeepSet RegisterUpkeep()
		{
			ModIdentity mod = BuiltInMods.Upkeep;
			UpkeepSet set = new UpkeepSet();
			set.On = LobbyRules.Toggle(mod, "upkeep.on", "Upkeep", false,
				"Guard towers eat food and lighthouses use wood or stone every turn; unpaid ones do not shoot, and unpaid lighthouses give no fish bonus. Each player chooses what to pay in the Upkeep window; a choice counts from the next turn.");
			Func<bool> whenOn = () => set.On.Value;
			set.TowerFood = LobbyRules.Number(mod, "upkeep.towerFood", "Food per guard tower", 1, 1, 5, 1, "Food each guard tower eats per turn.", whenOn);
			set.LighthouseCost = LobbyRules.Number(mod, "upkeep.lighthouseCost", "Wood or stone per lighthouse", 1, 1, 5, 1,
				"Wood or stone (whichever there is more of) each lighthouse uses per turn.", whenOn);
			set.OfferGold = LobbyRules.Number(mod, "upkeep.offerGold", "Cathedral offering (gold)", 4, 1, 20, 1,
				"Gold per Cathedral for an offering, which doubles its culture at the next harvest.", whenOn);
			LobbyGroup heading = LobbyGroups.Get("upkeep", "Upkeep");
			set.On.InGroup(heading);
			set.TowerFood.InGroup(heading);
			set.LighthouseCost.InGroup(heading);
			set.OfferGold.InGroup(heading);
			return set;
		}

		// ---------------------------------------------------------------- Casino 1.0.2 (Casino.cs:39-56; all hidden, edited in its own window)

		public sealed class CasinoSet
		{
			public LobbyRule<bool> On;
			public LobbyRule<int> Jackpot, Win, Bad, Catastrophe, Stake, Cooldown, WinGold, WinEach;
		}

		public static CasinoSet RegisterCasino()
		{
			ModIdentity mod = BuiltInMods.Casino;
			Func<bool> hidden = () => false;
			CasinoSet set = new CasinoSet
			{
				On = LobbyRules.Toggle(mod, "casino.on", "Casino", false, "Adds the Casino, a building (needs a University) where you can spin a wheel of fortune once in a while: good and bad outcomes.", hidden),
				Jackpot = LobbyRules.Number(mod, "casino.jackpot", "Jackpot chance (%)", 5, 0, 30, 5, "Chance of a tsunami on every other player.", hidden),
				Win = LobbyRules.Number(mod, "casino.win", "Win chance (%)", 15, 0, 60, 5, "Chance of winning gold or some of each resource.", hidden),
				Bad = LobbyRules.Number(mod, "casino.bad", "Bad luck chance (%)", 30, 0, 60, 5, "Chance of robbers from another island or a fire on your island.", hidden),
				Catastrophe = LobbyRules.Number(mod, "casino.catastrophe", "Catastrophe chance (%)", 5, 0, 30, 5, "Chance of a tsunami and a meteorite on your own island.", hidden),
				Stake = LobbyRules.Number(mod, "casino.stake", "Stake (gold)", 3, 1, 10, 1, "Gold a spin costs.", hidden),
				Cooldown = LobbyRules.Number(mod, "casino.cooldown", "Turns between spins", 3, 1, 10, 1, "How many turns a player waits between two spins.", hidden),
				WinGold = LobbyRules.Number(mod, "casino.winGold", "Gold win", 6, 1, 30, 1, "Gold a gold win gives.", hidden),
				WinEach = LobbyRules.Number(mod, "casino.winEach", "Win of each resource", 1, 1, 5, 1, "How much of each resource the other win gives.", hidden),
			};
			LobbyGroup heading = LobbyGroups.Get("casino", "Casino");
			set.On.InGroup(heading);
			foreach (LobbyRule<int> r in new[] { set.Jackpot, set.Win, set.Bad, set.Catastrophe, set.Stake, set.Cooldown, set.WinGold, set.WinEach })
				r.InGroup(heading);
			return set;
		}

		// ---------------------------------------------------------------- Revive 1.0.1 (Rules.cs:30-53)

		public sealed class ReviveSet
		{
			public LobbyRule<bool> On;
			public LobbyRule<int> Times, Full, NoCulture, Fresh, Seconds;
		}

		public static ReviveSet RegisterRevive()
		{
			ModIdentity mod = BuiltInMods.Revive;
			ReviveSet set = new ReviveSet();
			set.On = LobbyRules.Toggle(mod, "revive.on", "Revive", false,
				"When a human player loses the castle, the other living human players vote whether that player gets one spin of the wheel of revival (a majority is needed).");
			Func<bool> whenOn = () => set.On != null && set.On.Live;
			set.Times = LobbyRules.Number(mod, "revive.times", "Revivals per player", 1, 1, 5, 1, "How many times one player can lose the castle and get a vote in one match.", whenOn);
			set.Full = LobbyRules.Number(mod, "revive.full", "Back fully (%)", 15, 0, 100, 5, "Chance that the island, resources and technologies come back exactly as before the castle fell, culture included. The three chances together are at most 100 %; the rest of the wheel: the player stays out.", whenOn);
			set.NoCulture = LobbyRules.Number(mod, "revive.noCulture", "Without culture (%)", 15, 0, 100, 5, "Chance of coming back the same way, but without the stored culture.", whenOn);
			set.Fresh = LobbyRules.Number(mod, "revive.fresh", "Fresh start (%)", 20, 0, 100, 5, "Chance of the island as at the start of the match with the starting buildings; food, wood, stone and military full, 10 hammers, 15 culture, no gold; technologies are lost.", whenOn);
			set.Seconds = LobbyRules.Number(mod, "revive.seconds", "Voting time (s)", 60, 20, 120, 10, "How long the other players have to vote.", whenOn);
			LobbyGroup heading = LobbyGroups.Get("revive", "Revive");
			set.On.InGroup(heading);
			set.Times.InGroup(heading);
			set.Full.InGroup(heading);
			set.NoCulture.InGroup(heading);
			set.Fresh.InGroup(heading);
			set.Seconds.InGroup(heading);
			return set;
		}

		// ---------------------------------------------------------------- BuildingLimits 1.0.1 (Limits.cs:56-89)

		/// <summary>The group of the building limits (rules are made per buildable BASE building type, in the game's Types order).</summary>
		public static LobbyGroup BuildingLimitsGroup => LobbyGroups.Get("limits", "Building limits");

		/// <summary>
		/// <c>limits.&lt;BuildingTypeName enum name&gt;</c> (a building without an enum name: its number, the Casino <c>limits.24</c>),
		/// default = the suggested limit, 0..50*step, step = bulk size (walls count pieces). Never while the rules are fixed.
		/// </summary>
		public static LobbyRule<int> RegisterBuildingLimit(string typeName, string title, int suggested, int bulkSize)
		{
			bool pieces = bulkSize > 1;
			int step = pieces ? bulkSize : 1, max = 50 * step;
			return LobbyRules.Number(BuiltInMods.BuildingLimits, "limits." + typeName, title, Math.Clamp(suggested, 0, max), 0, max, step,
				pieces ? "Counted in pieces." : null).InGroup(BuildingLimitsGroup);
		}

		// ---------------------------------------------------------------- Tweaks 1.0.1 (AnonymousAttacks.cs:28-30)

		/// <summary>Visual only: never switched off, never blocks a rejoin. Tag <c>tweaks.anonymousAttacks@1.0.1</c>; the mod's own text.</summary>
		public static LobbyRule<bool> RegisterAnonymousAttacks() =>
			LobbyRules.Toggle(BuiltInMods.Tweaks, "tweaks.anonymousAttacks", "Anonymous attacks", false,
				"Hides who is attacking: no attacker flags next to the player names, no attack summaries at the top right of the scoreboard, and the other players' ships, units and projectiles in grey.",
				affectsSimulation: false);

		// ---------------------------------------------------------------- Cheats 1.0.0 meteor rules (Meteor.cs:35-40)

		public sealed class CheatsMeteorSet
		{
			public LobbyRule<int> Castle;
			public LobbyRule<int> LimitT;
		}

		public const int MeteorGameRule = 0, MeteorAnyMeteor = 1, MeteorNever = 2;

		/// <param name="unlocked">The Cheats mod shows them only while its cheats are unlocked (they still apply when hidden).</param>
		public static CheatsMeteorSet RegisterCheatsMeteor(Func<bool> unlocked)
		{
			ModIdentity mod = BuiltInMods.Cheats;
			LobbyGroup heading = LobbyGroups.Get("cheats", "Cheats");
			Func<bool> visible = unlocked ?? (() => false);
			CheatsMeteorSet set = new CheatsMeteorSet();
			set.Castle = LobbyRules.Choice(mod, "cheats.meteor.castle", "Castle hits", MeteorGameRule, new[] { "Game rule", "Any meteor", "Never" }, null, visible)
				.InGroup(heading);
			set.LimitT = LobbyRules.Number(mod, "cheats.meteor.limitT", "Meteor limit T", 0, 0, 4096, 16, "0 = game (128). Higher = later hits.",
				() => visible() && set.Castle.Live == MeteorGameRule).InGroup(heading);
			return set;
		}

		// ---------------------------------------------------------------- Speed-up 1.0.0 (built-in; the same mod exists for the original)

		public sealed class SpeedUpSet
		{
			public LobbyRule<bool> On;
			public LobbyRule<int> Factor;
			public LobbyRule<int> AutoTurn;
		}

		public const int SpeedUpAutoTurnDefault = 20;

		/// <summary>
		/// <c>speedup.on</c> Toggle off; <c>speedup.factor</c> Number 2, 1..3 step 1 (the phase clock's factor after a passed vote);
		/// <c>speedup.autoTurn</c> Number 20, 1..100 step 1 (the turn of the automatic vote; the original-game mod's Rules.cs, same order). All change
		/// the simulation's timing, so one lobby member without the tag <c>key@1.0.0</c> makes them fall back to the default for the whole match.
		/// </summary>
		public static SpeedUpSet RegisterSpeedUp()
		{
			ModIdentity mod = BuiltInMods.SpeedUp;
			SpeedUpSet set = new SpeedUpSet();
			set.On = LobbyRules.Toggle(mod, "speedup.on", "Speed-up", false,
				"The players can vote to make the game run faster (every timer, the disasters and the fights): one automatic vote (at turn 20 unless changed), and the host can start a vote at any time (once every 2 turns). Off when a player does not have it.");
			set.Factor = LobbyRules.Number(mod, "speedup.factor", "Speed (x)", 2, 1, 3, 1,
				"How many times faster the game runs once a vote passed.", () => set.On != null && set.On.Live);
			set.AutoTurn = LobbyRules.Number(mod, "speedup.autoTurn", "Automatic vote at turn", SpeedUpAutoTurnDefault, 1, 100, 1,
				"The turn at which the players vote automatically.", () => set.On != null && set.On.Live);
			LobbyGroup heading = LobbyGroups.Get("speedup", "Speed-up");
			set.On.InGroup(heading);
			set.Factor.InGroup(heading);
			set.AutoTurn.InGroup(heading);
			return set;
		}

		// ---------------------------------------------------------------- CivJapan 1.0.0 (no rule, no switch in the mod)

		public const string JapanKey = "dicemodders.japan";

		/// <summary>Registers Japan (id 78 by FNV-1a unless another key collides), looks like Viking; <paramref name="techTree"/> from its embedded tree.</summary>
		public static ModCivilization RegisterJapan(Func<DiceKingdoms.Game.TechTree> techTree) =>
			ModCivilizations.Add(BuiltInMods.CivJapan, JapanKey, "Japan", techTree, DiceKingdoms.Interface.Civilization.VIKING);
	}
}
