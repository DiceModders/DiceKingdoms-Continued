using System.Collections.Generic;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// "Rule on AND every member has the tag": the gate of balance values, unit stats, replaced built-in tech trees
	/// (cached per match) and rule-bound suggested building limits (not cached). Follows ModCore exactly, including its caching:
	/// during a match the FIRST evaluation is kept until the match ends, computed from this computer's member view at that moment and
	/// NOT from <c>modcore.decision</c> (on purpose: otherwise the rebuild and the originals could decide differently).
	/// Membership counts even when the rule is at its default.
	/// </summary>
	public sealed class EveryoneHasGate
	{
		private static readonly List<EveryoneHasGate> all = new List<EveryoneHasGate>();
		private bool? frozen;

		public LobbyRule<bool> Rule { get; }

		/// <summary>True: decided once per match (Balance / Units / ReplaceTree). False: asked every time (SuggestLimit with a rule).</summary>
		public bool CachedPerMatch { get; }

		internal EveryoneHasGate(LobbyRule<bool> rule, bool cachedPerMatch)
		{
			Rule = rule;
			CachedPerMatch = cachedPerMatch;
			all.Add(this);
		}

		/// <summary>The gate is open now.</summary>
		public bool Active
		{
			get
			{
				if (!ModFeatures.IsOn(Rule.Mod))
				{
					frozen = null;
					return false;
				}
				if (!ModLobby.InLobby)
				{
					frozen = null;
					return Rule.Value; // no Steam lobby (local game): the locally set rule
				}
				if (CachedPerMatch && ModLobby.MatchRunning)
				{
					frozen ??= Live;
					return frozen.Value;
				}
				frozen = null;
				return Live;
			}
		}

		private bool Live => Rule.Value && LobbyRules.EveryoneHas(Rule);

		internal void Reset()
		{
			// ModCore drops the cached decision only on its next out-of-match evaluation; dropping it at match start / end gives the same answers
			if (!ModLobby.MatchRunning) frozen = null;
		}

		internal static void ResetAllGates()
		{
			for (int i = 0; i < all.Count; i++) all[i].Reset();
		}
	}

	/// <summary>Gate registry and the hooks that tell gates' users to recompute.</summary>
	public static class ModGates
	{
		/// <summary>Who has which mod, a switch or a match state changed: gate users (balance, unit stats) recompute.</summary>
		public static event System.Action Recompute;

		/// <summary>A Toggle rule (default ON) of <paramref name="mod"/> plus its gate. Marks the mod as a simulation mod.</summary>
		public static EveryoneHasGate Register(ModIdentity mod, string ruleKey, string title, string description, bool cachedPerMatch = true, LobbyGroup group = null)
		{
			LobbyRule<bool> rule = LobbyRules.Toggle(mod, ruleKey, title, true, description);
			if (group != null) rule.InGroup(group);
			LobbyRules.MarkSimulation(mod);
			EveryoneHasGate gate = new EveryoneHasGate(rule, cachedPerMatch);
			rule.Changed += _ => RaiseRecompute();
			return gate;
		}

		/// <summary>A gate over an existing toggle rule (e.g. a suggested building limit bound to a feature's on-rule; not cached).</summary>
		public static EveryoneHasGate Over(LobbyRule<bool> rule, bool cachedPerMatch) => new EveryoneHasGate(rule, cachedPerMatch);

		internal static void ResetAll()
		{
			EveryoneHasGate.ResetAllGates();
			RaiseRecompute();
		}

		internal static void MembersChanged() => RaiseRecompute();

		private static void RaiseRecompute() => ModEvents.Raise(Recompute, "ModGates.Recompute");
	}
}
