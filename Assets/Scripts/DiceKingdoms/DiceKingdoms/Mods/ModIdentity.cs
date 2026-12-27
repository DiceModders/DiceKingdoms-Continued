using System;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Who a lobby rule, a civilization or a gameplay change belongs to, exactly as ModCore names a BepInEx plugin:
	/// GUID, plugin name and version (ModCore <c>LobbyMod</c>). Built-in features use the original mod's identity so original-game
	/// players with that mod see the rebuild as "has the mod" (the compatibility tag is <c>key@Version</c>).
	/// The DLL fingerprint ModCore publishes is always empty for the rebuild.
	/// </summary>
	public sealed class ModIdentity : IEquatable<ModIdentity>
	{
		public string Id { get; }

		public string Name { get; }

		public string Version { get; }

		public ModIdentity(string id, string name, string version)
		{
			if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A mod needs an id.", nameof(id));
			Id = id;
			Name = string.IsNullOrEmpty(name) ? id : name;
			Version = string.IsNullOrEmpty(version) ? "0" : version;
		}

		public bool Equals(ModIdentity other) => other != null && string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase);

		public override bool Equals(object obj) => Equals(obj as ModIdentity);

		public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Id);

		public override string ToString() => Name + " " + Version;
	}

	/// <summary>
	/// The original mods the rebuild has built in, with the versions it claims (
	/// the version current when each mod is built in). A new mod version needs these updated together with the feature code,
	/// otherwise the original players simply see the rebuild as "missing" it (rules fall back, nothing desyncs).
	/// </summary>
	public static class BuiltInMods
	{
		public static readonly ModIdentity LobbyRules = new ModIdentity("org.dicemodders.dicekingdoms.lobbyrules", "DiceKingdoms Lobby Rules", "1.0.1");

		public static readonly ModIdentity Upkeep = new ModIdentity("org.dicemodders.dicekingdoms.upkeep", "DiceKingdoms Upkeep", "1.0.3");

		public static readonly ModIdentity Casino = new ModIdentity("org.dicemodders.dicekingdoms.casino", "DiceKingdoms Casino", "1.0.2");

		public static readonly ModIdentity Revive = new ModIdentity("org.dicemodders.dicekingdoms.revive", "DiceKingdoms Revive", "1.0.2");

		public static readonly ModIdentity BuildingLimits = new ModIdentity("org.dicemodders.dicekingdoms.buildinglimits", "DiceKingdoms Building Limits", "1.0.2");

		public static readonly ModIdentity CivJapan = new ModIdentity("org.dicemodders.dicekingdoms.civjapan", "DiceKingdoms CivJapan", "1.0.0");

		/// <summary>
		/// Only its <c>tweaks.anonymousAttacks</c> rule matters for the protocol (visual, never switches off). 1.0.1: the mod's colour hook moved
		/// to ColoredPaperUtils.PlayerColor / Tint (where the game really colours ships, units, projectiles), as the rebuild already did.
		/// </summary>
		public static readonly ModIdentity Tweaks = new ModIdentity("org.dicemodders.dicekingdoms.tweaks", "DiceKingdoms Tweaks", "1.0.2");

		/// <summary>Local fixes only (lobby owner handoff, clock fix): no rules, not a simulation mod, so nothing is published for it.</summary>
		public static readonly ModIdentity Fixes = new ModIdentity("org.dicemodders.dicekingdoms.fixes", "DiceKingdoms Fixes", "1.0.0");

		/// <summary>Not built in as a mod; the rebuild only understands and publishes its meteor rules.</summary>
		public static readonly ModIdentity Cheats = new ModIdentity("org.dicemodders.dicekingdoms.cheats", "DiceKingdoms Cheats", "1.0.0");

		/// <summary>A local reskin of Europe (civ.json mode "reskin"): looks only, no rule, no civilization, publishes nothing.</summary>
		public static readonly ModIdentity EuropeReskin = new ModIdentity("civ.dicemodders.europereskin", "Civilization: Europe Reskin", "1.0.0");

		/// <summary>
		/// Speed-up: also an original-game mod (same identity, keys and protocol). Its rules publish the tags <c>speedup.on@1.0.0</c> and
		/// <c>speedup.factor@1.0.0</c> like a ModCore mod, so every lobby member without it (original game, vanilla or ModCore) makes them fall back
		/// to off.
		/// </summary>
		public static readonly ModIdentity SpeedUp = new ModIdentity("org.dicemodders.dicekingdoms.speedup", "DiceKingdoms Speed-up", "1.0.0");

		/// <summary>Technology limits 1.0.0: one hidden Text rule <c>techlimits.pairs</c>, per-island limits.</summary>
		public static readonly ModIdentity TechLimits = new ModIdentity("org.dicemodders.dicekingdoms.techlimits", "DiceKingdoms Technology Limits", "1.0.0");
	}
}
