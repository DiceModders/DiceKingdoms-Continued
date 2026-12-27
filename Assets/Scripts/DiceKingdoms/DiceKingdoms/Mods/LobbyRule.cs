using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	public enum LobbyRuleKind
	{
		Toggle = 0,
		Number = 1,
		Choice = 2,
		Text = 3
	}

	/// <summary>Non-generic view of a lobby rule: what a screen or the protocol needs.</summary>
	public interface ILobbyRule
	{
		string Key { get; }
		LobbyRuleKind Kind { get; }
		ModIdentity Mod { get; }
		string Title { get; }
		string Description { get; }
		bool AffectsSimulation { get; }
		/// <summary>The result of the rule's visible callback (true without one). A hidden rule still applies its value.</summary>
		bool Visible { get; }
		/// <summary>True for the host (Steam owner) while the lobby is open, and locally without a Steam lobby.</summary>
		bool Editable { get; }
		bool IsNonDefault { get; }
		LobbyGroup Group { get; }
		int Min { get; }
		int Max { get; }
		int Step { get; }
		/// <summary>Choice rules: the names of the values 0, 1, 2 ... in the current language; null otherwise.</summary>
		IReadOnlyList<string> Choices { get; }
		/// <summary>UI only: why the rule's value is not used now and its row is locked ("Set by Technology limits"), else null.</summary>
		string LockedBy { get; }
		/// <summary>UI only: the rule can be locked (its row keeps a line for the reason).</summary>
		bool Lockable { get; }
		/// <summary>UI only: the rule is edited in a window of its own feature (Game values' two ticks), so the lobby list has no line for it.</summary>
		bool OwnWindow { get; }
		/// <summary>The live value as ModCore's lobby-data text (Toggle 1/0, Number / Choice invariant integer, Text raw): lobby presets.</summary>
		string LiveText { get; }
		/// <summary>Reads <paramref name="raw"/> like a lobby value (parse, clamp) and sets it (host, before the match); false when unreadable or refused.</summary>
		bool TrySetText(string raw);
		/// <summary>Raised on every computer when the value to simulate with changes.</summary>
		event Action ValueChanged;
	}

	internal interface ILobbyRuleInternal : ILobbyRule
	{
		/// <summary>Fixed for the match with a non-default value that changes the simulation.</summary>
		bool InUse { get; }
		void Freeze();
		bool FreezeFrom(string raw);
		string FrozenRaw { get; }
		void Unfreeze();
		void Reevaluate();
	}

	/// <summary>
	/// A setting the host edits in the lobby and everybody with the same mod follows (ModCore <c>LobbyRule&lt;T&gt;</c>).
	/// Stored by the host in lobby data <c>modcore.rule.&lt;key&gt;</c> with ModCore's exact texts; an absent or unreadable value reads as
	/// <see cref="Default"/>. <see cref="Value"/> is the live value while the lobby is open and the frozen copy during a match.
	/// </summary>
	public sealed class LobbyRule<T> : ILobbyRuleInternal
	{
		private readonly Func<T, string> write;
		private readonly Func<string, (bool ok, T value)> read;
		private readonly Func<bool> visible;
		private readonly string title;
		private readonly string description;
		private readonly string storageKey;
		private IReadOnlyList<string> choices;
		private T frozen;
		private bool isFrozen;
		private T reported;
		private T local;
		private bool hasLocal;
		// last lobby text and its parsed value: the same text is not parsed again
		private string lastRaw;
		private bool lastOk;
		private T lastValue;

		internal LobbyRule(ModIdentity mod, LobbyRuleKind kind, string key, string title, T defaultValue, string description, Func<bool> visible,
			bool affectsSimulation, Func<T, string> write, Func<string, (bool ok, T value)> read)
		{
			Mod = mod;
			Kind = kind;
			Key = key;
			this.title = title;
			Default = defaultValue;
			this.description = description;
			this.visible = visible;
			AffectsSimulation = affectsSimulation;
			this.write = write;
			this.read = read;
			storageKey = LobbyRules.RulePrefix + key;
			reported = defaultValue;
		}

		public string Key { get; }

		public LobbyRuleKind Kind { get; }

		public ModIdentity Mod { get; }

		public T Default { get; }

		public bool AffectsSimulation { get; }

		public int Min { get; internal set; }

		public int Max { get; internal set; }

		public int Step { get; internal set; } = 1;

		/// <summary>
		/// Title in the current language: <see cref="TitleSource"/> when set (Building Limits: the game's own building name), else texts key
		/// <c>rule.&lt;Key&gt;.title</c> of the mod, else the English given in code.
		/// </summary>
		public string Title
		{
			get
			{
				if (TitleSource != null)
				{
					string own = null;
					try { own = TitleSource(); }
					catch (Exception e) { Debug.LogWarning($"[Mods] lobby rule '{Key}': title failed: {e.Message}"); }
					if (!string.IsNullOrEmpty(own)) return own;
				}
				return ModTexts.Lookup(Mod, "rule." + Key + ".title", title);
			}
		}

		/// <summary>A title made at draw time in the current language (UI only; never on the wire). Null: the texts / code title.</summary>
		public Func<string> TitleSource { get; set; }

		/// <summary>UI only: gives the reason the rule is locked now (null = not locked). Building limits: an owned building ("Set by Technology limits").</summary>
		public Func<string> LockSource { get; set; }

		public bool Lockable => LockSource != null;

		public bool OwnWindow { get; set; }

		public string LockedBy
		{
			get
			{
				if (LockSource == null) return null;
				try
				{
					string why = LockSource();
					return string.IsNullOrEmpty(why) ? null : why;
				}
				catch (Exception e)
				{
					Debug.LogWarning($"[Mods] lobby rule '{Key}': lock check failed: {e.Message}");
					return null;
				}
			}
		}

		public string Description => description == null ? null : ModTexts.Lookup(Mod, "rule." + Key + ".description", description);

		public IReadOnlyList<string> Choices
		{
			get
			{
				if (choices == null) return null;
				string[] list = new string[choices.Count];
				for (int i = 0; i < list.Length; i++)
					list[i] = ModTexts.Lookup(Mod, "rule." + Key + ".choice." + i, choices[i]);
				return list;
			}
		}

		internal void SetChoices(IReadOnlyList<string> names) => choices = names;

		public LobbyGroup Group { get; private set; }

		/// <summary>The value to simulate with: frozen during a match, else <see cref="Live"/>.</summary>
		public T Value => isFrozen ? frozen : Live;

		/// <summary>The host's value as the lobby says now (ignores the freeze); outside a Steam lobby the locally set value, else the default.</summary>
		public T Live
		{
			get
			{
				if (!ModLobby.InLobby) return hasLocal ? local : Default;
				string raw = ModLobby.GetLobbyData(storageKey);
				if (string.IsNullOrEmpty(raw)) return Default;
				if (!string.Equals(raw, lastRaw, StringComparison.Ordinal))
				{
					(bool ok, T value) = read(raw);
					lastRaw = raw;
					lastOk = ok;
					lastValue = value;
				}
				return lastOk ? lastValue : Default;
			}
		}

		public bool Editable => !ModLobby.RulesFrozen && (ModLobby.IsHost || !ModLobby.InLobby);

		public bool Visible
		{
			get
			{
				try { return visible == null || visible(); }
				catch (Exception e) { Debug.LogWarning($"[Mods] lobby rule '{Key}': visible() failed: {e.Message}"); return true; }
			}
		}

		public bool IsNonDefault => !EqualityComparer<T>.Default.Equals(Live, Default);

		/// <summary>Raised on every computer when <see cref="Value"/> changes.</summary>
		public event Action<T> Changed;

		public event Action ValueChanged;

		/// <summary>Lists the rule under a heading (null: the general part). Returns the rule.</summary>
		public LobbyRule<T> InGroup(LobbyGroup group)
		{
			if (Group == group) return this;
			Group = group;
			LobbyGroups.RaiseChanged();
			return this;
		}

		/// <summary>Writes a new value into the lobby (host only, before the match). False when not accepted.</summary>
		public bool TrySet(T value)
		{
			if (!Editable) return false;
			if (!ModLobby.InLobby)
			{
				local = value;
				hasLocal = true;
				Reevaluate();
				return true;
			}
			if (!ModLobby.SetLobbyData(storageKey, write(value))) return false;
			Reevaluate(); // the own data callback may come later (or not at all)
			return true;
		}

		/// <summary>The value as lobby-data text (ModCore's writer).</summary>
		public string Write(T value) => write(value);

		public string LiveText => write(Live);

		public bool TrySetText(string raw)
		{
			if (raw == null) return false;
			(bool ok, T value) = read(raw);
			return ok && TrySet(value);
		}

		// ---- internal

		bool ILobbyRuleInternal.InUse => AffectsSimulation && isFrozen && !EqualityComparer<T>.Default.Equals(frozen, Default);

		void ILobbyRuleInternal.Freeze()
		{
			lastRaw = null; // read the lobby fresh
			T live = Live;
			frozen = live;
			// a rule that changes the simulation is used only when every lobby member has this mod in the same version;
			// every computer reads the same lobby data, so all decide alike
			string missing = AffectsSimulation && !EqualityComparer<T>.Default.Equals(live, Default) ? LobbyRules.FirstMissing(this) : null;
			if (missing != null)
			{
				frozen = Default;
				Debug.LogWarning($"[Mods] lobby rule '{Key}' is off for this match: {missing} does not have {Mod.Name} {Mod.Version}.");
			}
			isFrozen = true;
			if (missing != null) Reevaluate();
		}

		bool ILobbyRuleInternal.FreezeFrom(string raw)
		{
			if (raw == null) return false;
			(bool ok, T value) = read(raw);
			if (!ok) return false;
			frozen = value;
			isFrozen = true;
			Reevaluate();
			return true;
		}

		string ILobbyRuleInternal.FrozenRaw => write(isFrozen ? frozen : Live);

		void ILobbyRuleInternal.Unfreeze()
		{
			isFrozen = false;
			Reevaluate();
		}

		void ILobbyRuleInternal.Reevaluate() => Reevaluate();

		private void Reevaluate()
		{
			T now = Value;
			if (EqualityComparer<T>.Default.Equals(now, reported)) return;
			reported = now;
			ModEvents.Raise(Changed, now, "lobby rule '" + Key + "' Changed");
			ModEvents.Raise(ValueChanged, "lobby rule '" + Key + "' ValueChanged");
		}
	}

	/// <summary>A heading lobby rules are listed under (ModCore <c>LobbyGroup</c>). Only data: the screen decides how to draw it.</summary>
	public sealed class LobbyGroup
	{
		private readonly string title;

		internal LobbyGroup(string key, string title, int order, int? civilization)
		{
			Key = key;
			this.title = title;
			Order = order;
			Civilization = civilization;
		}

		public string Key { get; }

		/// <summary>Built-in civilizations 100..104, registered ones 200+, mods' own groups as asked (default 500).</summary>
		public int Order { get; }

		public int? Civilization { get; }

		public bool StartsCollapsed { get; set; } = true;

		/// <summary>A heading whose rules are edited in the mod's own window (Casino): what [Open] on its line of the lobby list opens.</summary>
		public Action CustomWindow { get; set; }

		/// <summary>The heading: a civilization's name, else texts key <c>group.&lt;key&gt;.title</c> of any mod, else the given title.</summary>
		public string Title
		{
			get
			{
				if (Civilization is int c)
				{
					ModCivilization civ = ModCivilizations.Find(c);
					if (civ != null) return civ.Name;
					if (c >= 0 && c <= 4)
						return ModTexts.Game("civilization." + (DiceKingdoms.Interface.Civilization)c + ".name", ((DiceKingdoms.Interface.Civilization)c).ToString());
				}
				return ModTexts.LookupAny("group." + OwnKey + ".title", title);
			}
		}

		/// <summary>What the heading is about in one or two sentences: texts key <c>group.&lt;key&gt;.description</c> of any mod; null without one.</summary>
		public string Description => ModTexts.LookupAny("group." + OwnKey + ".description", null);

		private string OwnKey => Key.StartsWith("mod.", StringComparison.Ordinal) ? Key.Substring(4) : Key;
	}

	/// <summary>The lobby rule headings (ModCore <c>Lobby.Groups</c>).</summary>
	public static class LobbyGroups
	{
		private static readonly Dictionary<string, LobbyGroup> items = new Dictionary<string, LobbyGroup>(StringComparer.Ordinal);
		private static readonly List<LobbyGroup> sorted = new List<LobbyGroup>();

		/// <summary>A group was created or a rule moved into a group.</summary>
		public static event Action Changed;

		/// <summary>Every group, sorted by order then key.</summary>
		public static IReadOnlyList<LobbyGroup> All => sorted;

		/// <summary>A mod's own group (key stored as "mod.&lt;key&gt;").</summary>
		public static LobbyGroup Get(string key, string title, int order = 500)
		{
			if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("key is required", nameof(key));
			return GetRaw("mod." + key, title ?? key, order, null);
		}

		/// <summary>The group of a civilization (built-in 0..4 or registered).</summary>
		public static LobbyGroup ForCivilization(int civilization)
		{
			int order = civilization >= 0 && civilization <= 4 ? 100 + civilization : 200 + civilization;
			return GetRaw("civilization." + civilization, "Civilization " + civilization, order, civilization);
		}

		private static LobbyGroup GetRaw(string key, string title, int order, int? civilization)
		{
			if (items.TryGetValue(key, out LobbyGroup g)) return g;
			g = new LobbyGroup(key, title, order, civilization);
			items[key] = g;
			sorted.Add(g);
			sorted.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Key, b.Key));
			RaiseChanged();
			return g;
		}

		internal static void RaiseChanged() => ModEvents.Raise(Changed, "LobbyGroups.Changed");
	}
}
