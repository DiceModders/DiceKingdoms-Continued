using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	public enum MatchPhase
	{
		None = 0,
		Start = 1,
		Harvest = 2,
		Disasters = 3,
		Build = 4,
		Combat = 5,
		Win = 6
	}

	/// <summary>
	/// Match events for built-in features and plugins (ModCore <c>Match</c> / <c>MatchState</c>). The game code
	/// calls the hooks directly: GameState.Awake (attach to its Action fields), SpawnIslands (host freeze), IslandGrid.Awake (client freeze),
	/// FullReset (match end).
	/// </summary>
	public static class ModMatch
	{
		private static GameState game;

		public static MatchPhase Phase { get; private set; }

		public static int Turn { get; private set; }

		/// <summary>The current GameState (lobby or match scene), or null.</summary>
		public static GameState Game => game != null ? game : null;

		/// <summary>Every island exists on every computer (host: GameState.onIslandSpawned).</summary>
		public static event Action IslandsSpawned;

		/// <summary>The match started (rules are frozen by now).</summary>
		public static event Action Started;

		public static event Action<MatchPhase> PhaseEntered;

		public static event Action<MatchPhase> PhaseSynced;

		public static event Action GameOver;

		/// <summary>This computer came back into a running match (or became the new host after a migration).</summary>
		public static event Action Rejoined;

		/// <summary>The match ended (FullReset or a new game scene); rules follow the lobby again.</summary>
		public static event Action Ended;

		/// <summary>GameState.FullReset ran (also outside a match).</summary>
		public static event Action Reset;

		// ------------------------------------------------------------------ hooks called by the game code

		/// <summary>GameState.Awake: listen to the game's own match Actions (added after the game's own handlers, as ModCore).</summary>
		public static void Attach(GameState state)
		{
			if (state == null || state == game) return;
			// a new GameState means a new scene: a match that ended without FullReset is over now
			if (ModLobby.MatchRunning || ModLobby.RulesFrozen) MatchEnded();
			game = state;
			Phase = MatchPhase.None;
			Turn = 0;
			state.onIslandSpawned += OnIslandSpawned;
			state.onStartGame += OnStartGame;
			state.onEnterPhase += OnEnterPhase;
			state.onSyncPhase += OnSyncPhase;
			state.onEndGame += OnEndGame;
			state.onRejoin += OnRejoin;
		}

		/// <summary>Host: first line of GameState.SpawnIslands.</summary>
		public static void IslandsSpawning()
		{
			ModPresets.IslandsSpawning(); // before the freeze: the host's own settings, the timer not yet forced
			ModLobby.FreezeRules("islands spawning");
		}

		/// <summary>First line of IslandGrid.Awake: on a client (not the Steam owner) the first island arriving freezes the rules.</summary>
		public static void IslandAwake()
		{
			if (ModLobby.InLobby && !ModLobby.IsHost) ModLobby.FreezeRules("islands spawning");
		}

		/// <summary>End of GameState.FullReset.</summary>
		public static void FullReset()
		{
			MatchEnded();
			ModEvents.Raise(Reset, "ModMatch.Reset");
		}

		// ------------------------------------------------------------------ handlers

		private static void OnIslandSpawned() => ModEvents.Raise(IslandsSpawned, "ModMatch.IslandsSpawned");

		private static void OnStartGame()
		{
			if (!ModLobby.StartMatch()) return;
			DevLog.Info($"[Mods] match started (inLobby={ModLobby.InLobby}, host={ModLobby.IsHost}, rules={LobbyRules.All.Count}).");
			ModEvents.Raise(Started, "ModMatch.Started");
		}

		private static void OnEnterPhase()
		{
			GameState state = Game;
			if (state == null) return;
			Phase = Read(state);
			Turn = state.TurnCounter;
			ModEvents.Raise(PhaseEntered, Phase, "ModMatch.PhaseEntered");
		}

		private static void OnSyncPhase() => ModEvents.Raise(PhaseSynced, Phase, "ModMatch.PhaseSynced");

		private static void OnEndGame() => ModEvents.Raise(GameOver, "ModMatch.GameOver");

		private static void OnRejoin() => ModEvents.Raise(Rejoined, "ModMatch.Rejoined");

		private static void MatchEnded()
		{
			Phase = MatchPhase.None;
			Turn = 0;
			if (ModLobby.EndMatch())
			{
				DevLog.Info("[Mods] match ended.");
				ModEvents.Raise(Ended, "ModMatch.Ended");
			}
		}

		private static MatchPhase Read(GameState state)
		{
			object current = state.TurnPhase;
			if (current == null) return MatchPhase.None;
			if (ReferenceEquals(current, state.startPhase)) return MatchPhase.Start;
			if (ReferenceEquals(current, state.harvestPhase)) return MatchPhase.Harvest;
			if (ReferenceEquals(current, state.disastersPhase)) return MatchPhase.Disasters;
			if (ReferenceEquals(current, state.buildPhase)) return MatchPhase.Build;
			if (ReferenceEquals(current, state.combatPhase)) return MatchPhase.Combat;
			if (ReferenceEquals(current, state.winPhase)) return MatchPhase.Win;
			return MatchPhase.None;
		}
	}

	/// <summary>
	/// The host refuses, DURING a match, a (re)joining Steam id that lacks a rule tag the match uses or a mod civilization a player plays
	/// (ModCore <c>MatchGuard</c>). Never refuses before the match. Host = Steam lobby owner, as ModCore.
	/// </summary>
	public static class MatchGuard
	{
		/// <summary>What the joining player lacks, or null when they may join.</summary>
		public static string Missing(ulong steamId)
		{
			if (!ModLobby.RulesFrozen || !ModLobby.IsHost || steamId == 0 || steamId == ModLobby.LocalSteamId) return null;
			// Rebuild: data Steam already has but whose event is still queued counts (ModCore used only the event-fed cache).
			ModLobby.RefreshMember(steamId);
			ILobbyRule rule = LobbyRules.FirstInUseMissing(steamId);
			if (rule != null) return $"'{rule.Title}' from {rule.Mod.Name} {rule.Mod.Version}";
			// Speed-up changed the phase clock (also by the host's console command with the rule off): a joiner must follow it
			if (SpeedUpFeature.InUse && SpeedUpFeature.Rules != null && !ModLobby.MemberHasKey(steamId, LobbyRules.TagOf(SpeedUpFeature.Rules.On)))
				return $"{BuiltInMods.SpeedUp.Name} {BuiltInMods.SpeedUp.Version} (the game speed was changed)";
			if (ModCivilizations.All.Count == 0) return null;
			GameState state = ModMatch.Game;
			if (state == null) return null;
			List<Player> players = state.Players;
			for (int i = 0; i < players.Count; i++)
			{
				PlayerSkins skins = players[i] != null ? players[i].Skins : null;
				if (skins == null) continue;
				ModCivilization civ = ModCivilizations.Find((int)skins.Civilization);
				if (civ != null && !ModCivilizations.MemberHas(steamId, civ)) return $"the civilization '{civ.Name}' ({civ.Owner.Version})";
			}
			return null;
		}

		/// <summary>Called from the host's MLAPI approval during a match. False = refuse (the game's own "no such player" answer).</summary>
		public static bool MayRejoin(ulong steamId)
		{
			string missing;
			try { missing = Missing(steamId); }
			catch (Exception e)
			{
				Debug.LogException(e);
				return true;
			}
			if (missing == null) return true;
			Debug.LogWarning($"[Mods] {ModLobby.NameOf(steamId)} cannot join this match: it uses {missing}, which they do not have.");
			return false;
		}
	}

	/// <summary>A built-in feature or a plugin: installed once, then it works through the events of this namespace (no Harmony).</summary>
	public interface IModPlugin
	{
		ModIdentity Identity { get; }

		void Install();
	}

	/// <summary>Plugin registry and the "game data loaded" moment (ModCore <c>Civilizations.GameDataLoaded</c>).</summary>
	public static class ModHost
	{
		private static readonly List<IModPlugin> plugins = new List<IModPlugin>();
		private static Action gameDataLoaded;

		public static IReadOnlyList<IModPlugin> Plugins => plugins;

		public static bool IsGameDataLoaded { get; private set; }

		/// <summary>Raised once, when the game's data has loaded (main menu): prefabs, tech trees and texts exist from then on.</summary>
		public static event Action GameDataLoaded
		{
			add => gameDataLoaded += value;
			remove => gameDataLoaded -= value;
		}

		/// <summary>Installs a plugin once (a second registration of the same identity is ignored).</summary>
		public static void Register(IModPlugin plugin)
		{
			if (plugin == null) throw new ArgumentNullException(nameof(plugin));
			for (int i = 0; i < plugins.Count; i++)
				if (plugins[i].Identity.Equals(plugin.Identity)) return;
			plugins.Add(plugin);
			try { plugin.Install(); }
			catch (Exception e) { Debug.LogError($"[Mods] plugin {plugin.Identity} failed to install: {e}"); }
		}

		/// <summary>Runs <paramref name="action"/> now if the game data is loaded, else once when it is.</summary>
		public static void WhenGameDataLoaded(Action action)
		{
			if (action == null) return;
			if (IsGameDataLoaded)
			{
				try { action(); }
				catch (Exception e) { Debug.LogException(e); }
			}
			else
			{
				gameDataLoaded += action;
			}
		}

		/// <summary>MainMenu.Start (first time only).</summary>
		public static void RaiseGameDataLoaded()
		{
			if (IsGameDataLoaded) return;
			IsGameDataLoaded = true;
			Action handlers = gameDataLoaded;
			gameDataLoaded = null; // once
			ModEvents.Raise(handlers, "ModHost.GameDataLoaded");
		}
	}
}
