using System;
using System.Collections.Generic;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// One built-in feature (an original mod built into the rebuild) and its on/off switch, the equivalent of ModCore's
	/// <c>[General] Enabled</c> (<c>ModSwitch</c>): a feature that is off publishes nothing (its rules are left out of
	/// <c>modcore.mods</c>, <c>modcore.builds</c> and <c>modcore.decision</c>, so the others see it as missing), and every gate of it is off.
	/// A change of a gameplay feature's switch made from the islands spawning on waits until the match has ended.
	/// <para><see cref="Available"/> is set by the feature's own code once it is really built in; until then the feature
	/// registers no rules and its switch is not shown.</para>
	/// </summary>
	public sealed class BuiltInFeature
	{
		private bool applied;
		private bool wanted;

		public ModIdentity Mod { get; }

		/// <summary>A switch change of a gameplay feature waits for the end of a match.</summary>
		public bool AffectsSimulation { get; }

		/// <summary>The code of the feature is in the rebuild (its switch is shown in the settings).</summary>
		public bool Available { get; private set; }

		/// <summary>Whether the feature is on now (a gameplay feature keeps its state until the match ends).</summary>
		public bool IsOn => applied;

		/// <summary>Raised when <see cref="IsOn"/> changes.</summary>
		public event Action<bool> Changed;

		/// <summary>The switch's state before the settings are loaded and in a fresh settings file.</summary>
		public bool DefaultOn { get; }

		internal BuiltInFeature(ModIdentity mod, bool affectsSimulation, bool defaultOn = true)
		{
			Mod = mod;
			AffectsSimulation = affectsSimulation;
			DefaultOn = defaultOn;
			applied = wanted = defaultOn; // the mods' default: [General] Enabled = true (Europe Reskin: off)
		}

		/// <summary>Called once by the feature's code when it installs itself.</summary>
		public void MarkAvailable()
		{
			if (Available) return;
			Available = true;
			ModFeatures.RaiseListChanged();
		}

		/// <summary>Runs <paramref name="on"/> or <paramref name="off"/> now for the current state, and again on every change.</summary>
		public BuiltInFeature WhenOn(Action on, Action off = null)
		{
			void Run(bool v)
			{
				try { (v ? on : off)?.Invoke(); }
				catch (Exception e) { Debug.LogException(e); }
			}
			Run(applied);
			Changed += Run;
			return this;
		}

		internal void Want(bool value)
		{
			wanted = value;
			Apply();
		}

		internal void Apply()
		{
			if (wanted == applied) return;
			if (AffectsSimulation && (ModLobby.MatchRunning || ModLobby.RulesFrozen))
			{
				DevLog.Info($"[Mods] '{Mod.Name}' will be turned {(wanted ? "on" : "off")} when the match ends.");
				return;
			}
			applied = wanted;
			DevLog.Info($"[Mods] '{Mod.Name}' turned {(applied ? "on" : "off")}.");
			ModLobby.PublishMods();
			ModGates.ResetAll();
			ModEvents.Raise(Changed, applied, "feature switch");
		}
	}

	/// <summary>The registry of the built-in features (<see cref="BuiltInMods"/> identities) and their switches.</summary>
	public static class ModFeatures
	{
		private static readonly Dictionary<string, BuiltInFeature> byId = new Dictionary<string, BuiltInFeature>(StringComparer.OrdinalIgnoreCase);
		private static readonly List<BuiltInFeature> all = new List<BuiltInFeature>();

		public static readonly BuiltInFeature LobbyRules = Add(BuiltInMods.LobbyRules, true);
		public static readonly BuiltInFeature Upkeep = Add(BuiltInMods.Upkeep, true);
		public static readonly BuiltInFeature Casino = Add(BuiltInMods.Casino, true);
		public static readonly BuiltInFeature Revive = Add(BuiltInMods.Revive, true);
		public static readonly BuiltInFeature BuildingLimits = Add(BuiltInMods.BuildingLimits, true);
		public static readonly BuiltInFeature CivJapan = Add(BuiltInMods.CivJapan, true);
		public static readonly BuiltInFeature Tweaks = Add(BuiltInMods.Tweaks, false);
		public static readonly BuiltInFeature Cheats = Add(BuiltInMods.Cheats, true);
		public static readonly BuiltInFeature Fixes = Add(BuiltInMods.Fixes, false);
		// Looks only (the mod's [Reskin] Enabled switch); publishes nothing. Off by default in the rebuild (the mod's default is on).
		public static readonly BuiltInFeature EuropeReskin = Add(BuiltInMods.EuropeReskin, false, false);
		// Speed-up: its rules are registered under its own identity, so everybody without it makes them fall back.
		public static readonly BuiltInFeature SpeedUp = Add(BuiltInMods.SpeedUp, true);
		// Technology limits 1.0.0 (the mod's switch: affectsSimulation true; off -> its source gives no limits and the mod is announced missing)
		public static readonly BuiltInFeature TechLimits = Add(BuiltInMods.TechLimits, true);

		/// <summary>Every built-in feature, in a fixed order.</summary>
		public static IReadOnlyList<BuiltInFeature> All => all;

		/// <summary>A feature became available (its switch row appears in the settings).</summary>
		public static event Action ListChanged;

		private static BuiltInFeature Add(ModIdentity mod, bool affectsSimulation, bool defaultOn = true)
		{
			BuiltInFeature feature = new BuiltInFeature(mod, affectsSimulation, defaultOn);
			byId[mod.Id] = feature;
			all.Add(feature);
			return feature;
		}

		public static BuiltInFeature Find(string modId) => modId != null && byId.TryGetValue(modId, out BuiltInFeature f) ? f : null;

		/// <summary>ModCore's <c>ModSwitches.IsOn</c>: a mod without a switch is always on.</summary>
		public static bool IsOn(ModIdentity mod) => mod == null || !byId.TryGetValue(mod.Id, out BuiltInFeature f) || f.IsOn;

		/// <summary>The persisted switch changed (settings loaded or the player clicked it).</summary>
		internal static void SettingChanged(BuiltInFeature feature, bool value) => feature?.Want(value);

		/// <summary>A match ended: switches changed during the match take effect now.</summary>
		internal static void MatchEnded()
		{
			for (int i = 0; i < all.Count; i++) all[i].Apply();
		}

		internal static void RaiseListChanged() => ModEvents.Raise(ListChanged, "ModFeatures.ListChanged");
	}

	/// <summary>
	/// The built-in features' switches as a setting set, kept in a LOCAL file (GameSettings/mods.json, never Steam Cloud: the cloud
	/// files are shared with the original game). Default: every feature on, as the mods, except the Europe Reskin looks (off).
	/// </summary>
	[Serializable]
	public class ModSettings : SettingSet
	{
		public Setting<bool> lobbyRules = Switch(ModFeatures.LobbyRules);
		public Setting<bool> upkeep = Switch(ModFeatures.Upkeep);
		public Setting<bool> casino = Switch(ModFeatures.Casino);
		public Setting<bool> revive = Switch(ModFeatures.Revive);
		public Setting<bool> buildingLimits = Switch(ModFeatures.BuildingLimits);
		public Setting<bool> civJapan = Switch(ModFeatures.CivJapan);
		public Setting<bool> tweaks = Switch(ModFeatures.Tweaks);
		public Setting<bool> cheats = Switch(ModFeatures.Cheats);
		public Setting<bool> fixes = Switch(ModFeatures.Fixes);
		// named anew when its default became off: a mods.json written while the default was on (europeReskin: true) starts off once
		public Setting<bool> europeReskinLooks = Switch(ModFeatures.EuropeReskin);

		// Upkeep 1.0.3 choices (the mod's [Choices] config: PayGuardTowers true, PayLighthouses true, GuardTowersEatFirst false).
		public Setting<bool> upkeepPayTowers = new Setting<bool>(true);
		public Setting<bool> upkeepPayLighthouses = new Setting<bool>(true);
		public Setting<bool> upkeepTowersFirst = new Setting<bool>(false);

		// Tweaks 1.0.1 local options: [Chat] / [EventLog] Lines (0..20) and Seconds (0..120), 0 = the game's own value; [BuildKeys] BurnCastle;
		// its two ModCore hotkeys (pickaxe Q, burn X) as the game's own key paths.
		public Setting<int> tweaksChatLines = new Setting<int>(0, _ => TweaksQol.OptionsChanged());
		public Setting<int> tweaksChatSeconds = new Setting<int>(0, _ => TweaksQol.OptionsChanged());
		public Setting<int> tweaksEventLines = new Setting<int>(0, _ => TweaksQol.OptionsChanged());
		public Setting<int> tweaksEventSeconds = new Setting<int>(0, _ => TweaksQol.OptionsChanged());
		public Setting<bool> tweaksBurnCastle = new Setting<bool>(false);
		public Setting<InputSettings.InputSetting.Path> tweaksPickaxeKey =
			new Setting<InputSettings.InputSetting.Path>(new InputSettings.InputSetting.Path { value = "<Keyboard>/q" }, _ => TweaksQol.KeysChanged());
		public Setting<InputSettings.InputSetting.Path> tweaksBurnKey =
			new Setting<InputSettings.InputSetting.Path>(new InputSettings.InputSetting.Path { value = "<Keyboard>/x" }, _ => TweaksQol.KeysChanged());

		// Speed-up: the switch only says "this computer has it"; the lobby rule turns it on.
		public Setting<bool> speedUp = Switch(ModFeatures.SpeedUp);

		// Technology limits 1.0.0 ([General] Enabled, default on)
		public Setting<bool> techLimits = Switch(ModFeatures.TechLimits);

		// Lobby presets: apply <persistentDataPath>/presets/_last.txt once when this computer hosts a fresh lobby
		public Setting<bool> presetsRestoreLast = new Setting<bool>(true);

		public ModSettings()
		{
			name = "mods";
			remote = false;
		}

		private static Setting<bool> Switch(BuiltInFeature feature) =>
			new Setting<bool>(feature.DefaultOn, value => ModFeatures.SettingChanged(feature, value));

		/// <summary>The switch setting of a feature (null for one without a switch).</summary>
		public Setting<bool> SwitchOf(BuiltInFeature feature)
		{
			if (feature == ModFeatures.LobbyRules) return lobbyRules;
			if (feature == ModFeatures.Upkeep) return upkeep;
			if (feature == ModFeatures.Casino) return casino;
			if (feature == ModFeatures.Revive) return revive;
			if (feature == ModFeatures.BuildingLimits) return buildingLimits;
			if (feature == ModFeatures.CivJapan) return civJapan;
			if (feature == ModFeatures.Tweaks) return tweaks;
			if (feature == ModFeatures.Cheats) return cheats;
			if (feature == ModFeatures.Fixes) return fixes;
			if (feature == ModFeatures.EuropeReskin) return europeReskinLooks;
			if (feature == ModFeatures.SpeedUp) return speedUp;
			if (feature == ModFeatures.TechLimits) return techLimits;
			return null;
		}
	}

	/// <summary>Raising events with every handler isolated (one failing handler must not stop the others).</summary>
	internal static class ModEvents
	{
		public static void Raise(Action handler, string what)
		{
			if (handler == null) return;
			Delegate[] list = handler.GetInvocationList();
			for (int i = 0; i < list.Length; i++)
			{
				try { ((Action)list[i])(); }
				catch (Exception e) { Debug.LogError("[Mods] " + what + " handler failed: " + e); }
			}
		}

		public static void Raise<T>(Action<T> handler, T value, string what)
		{
			if (handler == null) return;
			Delegate[] list = handler.GetInvocationList();
			for (int i = 0; i < list.Length; i++)
			{
				try { ((Action<T>)list[i])(value); }
				catch (Exception e) { Debug.LogError("[Mods] " + what + " handler failed: " + e); }
			}
		}
	}
}
