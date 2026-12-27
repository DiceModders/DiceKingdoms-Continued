using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>A civilization added by a built-in feature or plugin (ModCore <c>ModCivilization</c>).</summary>
	public sealed class ModCivilization
	{
		internal ModCivilization(ModIdentity owner, string key, int id, string name, Func<TechTree> techTree, Civilization looksLike)
		{
			Owner = owner;
			Key = key;
			Id = id;
			this.name = name;
			TechTree = techTree;
			LooksLike = looksLike;
		}

		public ModIdentity Owner { get; }

		/// <summary>Stable key, e.g. "dicemodders.japan"; the id is derived from it.</summary>
		public string Key { get; }

		/// <summary>This computer's civilization number, 5..127 (the wire carries one signed byte).</summary>
		public int Id { get; }

		private readonly string name;
		private Dictionary<string, string> names;

		/// <summary>The name in the current language (ModCore Civilizations.Rename: per language, English, else the registered name).</summary>
		public string Name => names != null && ModTexts.Pick(names, ModTexts.Language, true, out string text, out _) && !string.IsNullOrEmpty(text) ? text : name;

		/// <summary>Names per language code ("en", "ru", "zh-CN", ...).</summary>
		public void Rename(Dictionary<string, string> byLanguage) => names = byLanguage;

		internal Func<TechTree> TechTree { get; }

		/// <summary>The built-in civilization whose biome and models it borrows (ModCore "SkinsLike").</summary>
		public Civilization LooksLike { get; }

		public Civilization AsCivilization => (Civilization)Id;
	}

	/// <summary>
	/// Mod civilizations: numbers, who may pick one, the castle click cycle, the host-side guard
	/// and the tech tree hook point. The wire translation lives in <see cref="CivilizationTable"/>.
	/// </summary>
	public static class ModCivilizations
	{
		public const int FirstId = 5;
		public const int LastId = 127;

		private static readonly List<ModCivilization> items = new List<ModCivilization>();
		private static readonly TreeReplacement[] builtInTrees = new TreeReplacement[5];
		private static int replacedTrees;

		private sealed class TreeReplacement
		{
			public Func<TechTree> Provider;
			public EveryoneHasGate Gate;
			public TechTree Cached;
		}

		public static IReadOnlyList<ModCivilization> All => items;

		public static event Action<ModCivilization> Added;

		public static event Action<ModCivilization> Removed;

		public static ModCivilization Find(int id)
		{
			for (int i = 0; i < items.Count; i++)
				if (items[i].Id == id) return items[i];
			return null;
		}

		/// <summary>FNV-1a 32 over the key's UTF-16 chars, id = 5 + h % 123; a number taken by ANOTHER key moves to the next free one (127 wraps to 5).</summary>
		public static int AllocateId(string key)
		{
			uint h = 2166136261;
			for (int i = 0; i < key.Length; i++)
			{
				h ^= key[i];
				h *= 16777619;
			}
			int id = FirstId + (int)(h % (uint)(LastId - FirstId + 1));
			for (int tries = 0; tries <= LastId - FirstId && TakenByOther(id, key); tries++)
				id = id == LastId ? FirstId : id + 1;
			return id;
		}

		private static bool TakenByOther(int id, string key)
		{
			for (int i = 0; i < items.Count; i++)
				if (items[i].Id == id && items[i].Key != key) return true;
			return false;
		}

		/// <summary>
		/// Adds a civilization. <paramref name="techTree"/> gives its tree (asked on every lookup: return the same instance); null = the look-alike's.
		/// Its owner becomes a simulation mod; the civilization is published in <c>modcore.civs</c> as <c>key@version</c>.
		/// </summary>
		public static ModCivilization Add(ModIdentity owner, string key, string name, Func<TechTree> techTree, Civilization looksLike)
		{
			if (owner == null) throw new ArgumentNullException(nameof(owner));
			if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("key is required", nameof(key));
			if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("name is required", nameof(name));
			if ((int)looksLike < 0 || (int)looksLike > 4) throw new ArgumentOutOfRangeException(nameof(looksLike), "a built-in civilization 0..4");
			int id = AllocateId(key);
			ModCivilization replaced = Find(id);
			if (replaced != null)
			{
				if (replaced.Name != name) Debug.LogWarning($"[Mods] civilization id {id} is already used by '{replaced.Name}' - '{name}' replaces it.");
				items.Remove(replaced);
				ModEvents.Raise(Removed, replaced, "ModCivilizations.Removed");
			}
			ModCivilization civ = new ModCivilization(owner, key, id, name, techTree, looksLike);
			items.Add(civ);
			LobbyGroups.ForCivilization(id);
			LobbyRules.MarkSimulation(owner);
			ModLobby.PublishMods(); // the others learn this client knows it; the host also adds it to the table
			ModEvents.Raise(Added, civ, "ModCivilizations.Added");
			return civ;
		}

		private static readonly Dictionary<int, string> buildOrders = new Dictionary<int, string>();

		/// <summary>
		/// The AI build orders of a mod civilization (ModCore Civilizations.AddBuildOrders, host-only AI): the game's block format; every
		/// <c>civilization=</c> value becomes the civilization's local number. Returns the number of blocks.
		/// </summary>
		public static int SetBuildOrders(ModCivilization civ, string text)
		{
			if (civ == null || string.IsNullOrEmpty(text)) return 0;
			string fixedText = System.Text.RegularExpressions.Regex.Replace(text, @"civilization=\w+", "civilization=" + civ.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
			buildOrders[civ.Id] = "\n" + fixedText + "\n";
			return System.Text.RegularExpressions.Regex.Matches(fixedText, @"civilization=\d+").Count;
		}

		/// <summary>AIPlay.InitBuildOrders: the blocks of every registered civilization that has its own orders.</summary>
		public static string ExtraBuildOrders()
		{
			if (buildOrders.Count == 0) return string.Empty;
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			for (int i = 0; i < items.Count; i++)
				if (buildOrders.TryGetValue(items[i].Id, out string text)) sb.Append(text);
			return sb.ToString();
		}

		public static void Remove(ModCivilization civ)
		{
			if (civ == null || !items.Remove(civ)) return;
			ModLobby.PublishMods(); // the table keeps its number (numbers never move)
			Guard();                // host: players standing on it move to the look-alike
			ModEvents.Raise(Removed, civ, "ModCivilizations.Removed");
		}

		/// <summary>"key@version" (ModCore <c>LobbyState.CivTag</c>).</summary>
		public static string TagOf(ModCivilization civ) => ModLobby.CleanCiv(civ.Key) + "@" + ModLobby.CleanCiv(civ.Owner.Version);

		/// <summary>The built-in civilization a number borrows its looks from: itself for 0..4, the look-alike for a mod civilization, else Europe.</summary>
		public static Civilization LooksOf(int civilization)
		{
			if (civilization >= 0 && civilization <= 4) return (Civilization)civilization;
			ModCivilization civ = Find(civilization);
			return civ != null ? civ.LooksLike : Civilization.EUROPE;
		}

		// ------------------------------------------------------------------ who may pick one (8.3)

		/// <summary>In a lobby: the civilization is in the host's table and every other member published the same key@version.</summary>
		public static bool EveryoneHas(ModCivilization civ)
		{
			if (!ModLobby.InLobby) return true;
			if (CivilizationTable.NumberOf(civ) < 0) return false;
			string tag = TagOf(civ);
			IReadOnlyList<LobbyMember> members = ModLobby.Members;
			ulong me = ModLobby.LocalSteamId;
			for (int i = 0; i < members.Count; i++)
			{
				if (members[i].SteamId == me) continue;
				if (!ModLobby.MemberHasCivilizationTag(members[i].SteamId, tag)) return false;
			}
			return true;
		}

		public static bool MemberHas(ulong steamId, ModCivilization civ) => ModLobby.MemberHasCivilizationTag(steamId, TagOf(civ));

		// ------------------------------------------------------------------ skins

		/// <summary>
		/// Player skins for a civilization number of THIS computer: built-in 0..4 as the game; a registered mod civilization is built with its
		/// look-alike and keeps its real number; an unknown number becomes Europe (never throws).
		/// </summary>
		public static PlayerSkins CreateSkins(int civilization, SkinRegistry registry)
		{
			if (civilization >= 0 && civilization <= 4) return new PlayerSkins((Civilization)civilization, registry);
			ModCivilization civ = Find(civilization);
			if (civ != null) return PlayerSkins.ForModCivilization(civ.AsCivilization, civ.LooksLike, registry);
			LogUnknown(civilization);
			return new PlayerSkins(Civilization.EUROPE, registry);
		}

		private static readonly HashSet<int> reportedUnknown = new HashSet<int>();

		private static void LogUnknown(int civilization)
		{
			if (reportedUnknown.Add(civilization))
				Debug.LogWarning($"[Mods] civilization {civilization} is not known here (a mod the host has is missing); shown as Europe.");
		}

		// ------------------------------------------------------------------ castle click cycle (8.4, host)

		/// <summary>
		/// Server side of <c>Player.NextCivilization</c> (match not started): after the player's LAST unlocked built-in civilization comes the
		/// first mod civilization everybody has, then the next, then the game's own wrap. False = let the game do its own step.
		/// </summary>
		internal static bool TryNextCivilization(Player player, SkinRegistry registry, out PlayerSkins next)
		{
			next = null;
			if (items.Count == 0) return false;
			PlayerSkins current = player.Skins;
			if (current == null) return false;
			List<ModCivilization> offered = null;
			for (int i = 0; i < items.Count; i++)
				if (EveryoneHas(items[i])) (offered ??= new List<ModCivilization>(items.Count)).Add(items[i]);
			if (offered == null) return false; // nothing to add for this lobby
			int previous = (int)current.Civilization;
			int index = -1;
			for (int i = 0; i < offered.Count; i++)
				if (offered[i].Id == previous) index = i;
			if (index < 0 && Find(previous) != null) return false; // on a mod civilization somebody lacks: back to the game's cycle

			int nextId = -1;
			if (index >= 0)
			{
				if (index + 1 < offered.Count) nextId = offered[index + 1].Id; // otherwise the game wraps to its first civilization
			}
			else
			{
				Civilization[] unlocked = player.Inventory.UnlockedCivilizations;
				if (unlocked != null && unlocked.Length > 0 && (int)unlocked[unlocked.Length - 1] == previous) nextId = offered[0].Id;
			}
			if (nextId < 0) return false;
			ModCivilization civ = Find(nextId);
			next = PlayerSkins.ForModCivilization(civ.AsCivilization, civ.LooksLike, registry);
			return true;
		}

		// ------------------------------------------------------------------ guard (8.5, host)

		/// <summary>
		/// Host, lobby open: every server-owned player standing on a mod civilization that not everybody has (or this computer no longer has)
		/// is moved to its look-alike (else Europe). Runs only on member join/leave and civilization-list changes.
		/// </summary>
		public static void Guard()
		{
			try
			{
				if (!ModLobby.InLobby || !ModLobby.IsHost || ModLobby.RulesFrozen) return;
				if (items.Count == 0 && !CivilizationTable.Active) return; // nobody can stand on a mod civilization: skip the scene search
				MLAPI.NetworkingManager networking = MLAPI.NetworkingManager.Singleton;
				if (networking == null || !networking.IsServer) return; // only the game server owns the players' skins
				Player[] players = UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None);
				for (int i = 0; i < players.Length; i++)
				{
					Player player = players[i];
					if (player == null) continue;
					PlayerSkins current = player.Skins;
					if (current == null) continue;
					int number = (int)current.Civilization;
					if (number < FirstId) continue;
					ModCivilization civ = Find(number);
					if (civ != null && EveryoneHas(civ)) continue;
					player.SetSkins(new PlayerSkins(civ != null ? civ.LooksLike : Civilization.EUROPE, player.SkinRegistry));
					Debug.LogWarning(civ != null
						? $"[Mods] '{civ.Name}' is not installed for everybody in the lobby; a player was moved to the civilization it looks like."
						: $"[Mods] civilization {number} was removed; a player was moved to Europe.");
				}
			}
			catch (Exception e) { Debug.LogException(e); }
		}

		// ------------------------------------------------------------------ tech trees (8.6, lock-step)

		/// <summary>
		/// Hook of <c>Technologies.TechTree</c>: a built-in civilization with an active replacement tree gets it; a registered civilization gets
		/// its provider's tree, else its look-alike's. False = the game's own lookup (the only path when nothing is registered).
		/// </summary>
		internal static bool TryGetTechTree(Technologies technologies, Civilization civilization, out TechTree tree)
		{
			tree = null;
			int id = (int)civilization;
			if (id >= 0 && id <= 4)
			{
				if (replacedTrees == 0) return false;
				TreeReplacement r = builtInTrees[id];
				if (r == null || !r.Gate.Active) return false;
				if (r.Cached == null)
				{
					try { r.Cached = r.Provider(); }
					catch (Exception e) { Debug.LogError("[Mods] replacement tech tree of " + civilization + " failed: " + e); }
				}
				tree = r.Cached;
				return tree != null;
			}
			ModCivilization civ = Find(id);
			if (civ == null) return false;
			if (civ.TechTree != null)
			{
				try { tree = civ.TechTree(); }
				catch (Exception e) { Debug.LogError($"[Mods] tech tree provider of '{civ.Name}': {e}"); }
				if (tree != null) return true;
			}
			tree = technologies.TechTree(civ.LooksLike);
			return tree != null;
		}

		/// <summary>
		/// A different tech tree for a BUILT-IN civilization (ModCore <c>ReplaceTree</c>): a Toggle rule (default on) in the civilization's group;
		/// the tree is used only with no Steam lobby, or when the rule is on and every member has the mod (cached per match).
		/// </summary>
		public static LobbyRule<bool> ReplaceTree(ModIdentity owner, Civilization builtIn, Func<TechTree> tree, string ruleKey, string title, string description = null)
		{
			int id = (int)builtIn;
			if (id < 0 || id > 4) throw new ArgumentOutOfRangeException(nameof(builtIn), "0..4 (a mod civilization gives its tree to Add)");
			if (tree == null) throw new ArgumentNullException(nameof(tree));
			EveryoneHasGate gate = ModGates.Register(owner, ruleKey, title,
				description ?? "Uses this mod's tech tree for " + builtIn + ". Only when every player has the mod; otherwise the original tree.",
				true, LobbyGroups.ForCivilization(id));
			if (builtInTrees[id] == null) replacedTrees++;
			builtInTrees[id] = new TreeReplacement { Provider = tree, Gate = gate };
			return gate.Rule;
		}
	}

	/// <summary>
	/// The host's numbers for mod civilizations (lobby data <c>modcore.civtable</c>) and the translation at the only
	/// place a civilization number crosses the network, the player skins byte. Local numbers never change; the table only grows and is frozen
	/// with the rules. Without a table nothing is translated.
	/// </summary>
	public static class CivilizationTable
	{
		public const string Key = "modcore.civtable";

		private static string raw;
		private static readonly Dictionary<string, int> byKey = new Dictionary<string, int>(StringComparer.Ordinal);
		private static readonly Dictionary<int, string> byNumber = new Dictionary<int, string>();
		private static readonly List<string> order = new List<string>(); // table order (kept when the host rebuilds it)
		private static bool frozen;

		public static bool Active => byKey.Count > 0;

		/// <summary>Re-reads the lobby value (cheap when unchanged). Not while frozen.</summary>
		public static void Read(string value)
		{
			if (frozen || value == raw) return;
			raw = value;
			byKey.Clear();
			byNumber.Clear();
			order.Clear();
			if (string.IsNullOrEmpty(value) || !value.StartsWith("v1", StringComparison.Ordinal)) return;
			foreach (string part in value.Substring(2).Split(';'))
			{
				int eq = part.LastIndexOf('=');
				if (eq <= 0 || !int.TryParse(part.Substring(eq + 1), out int n)) continue;
				if (n < ModCivilizations.FirstId || n > ModCivilizations.LastId || byNumber.ContainsKey(n)) continue;
				string key = part.Substring(0, eq);
				if (byKey.ContainsKey(key)) continue;
				byKey[key] = n;
				byNumber[n] = key;
				order.Add(key);
			}
		}

		/// <summary>Host: the existing table plus this computer's missing civilizations (own number when free, else the next free one).</summary>
		public static string Build(string existing)
		{
			Read(existing);
			List<string> keys = new List<string>(order);
			Dictionary<string, int> numbers = new Dictionary<string, int>(byKey, StringComparer.Ordinal);
			HashSet<int> used = new HashSet<int>(byNumber.Keys);
			IReadOnlyList<ModCivilization> civs = ModCivilizations.All;
			for (int i = 0; i < civs.Count; i++)
			{
				ModCivilization c = civs[i];
				string key = Clean(c.Key);
				if (numbers.ContainsKey(key)) continue;
				int n = c.Id;
				for (int tries = 0; used.Contains(n) && tries <= ModCivilizations.LastId - ModCivilizations.FirstId; tries++)
					n = n == ModCivilizations.LastId ? ModCivilizations.FirstId : n + 1;
				if (used.Contains(n))
				{
					Debug.LogWarning($"[Mods] civilization table is full: '{c.Name}' cannot be played in this lobby.");
					continue;
				}
				numbers[key] = n;
				keys.Add(key);
				used.Add(n);
			}
			StringBuilder sb = new StringBuilder("v1");
			for (int i = 0; i < keys.Count; i++)
				sb.Append(keys[i]).Append('=').Append(numbers[keys[i]].ToString(CultureInfo.InvariantCulture)).Append(';');
			return sb.ToString();
		}

		internal static void Freeze() => frozen = true;

		internal static void Unfreeze() => frozen = false;

		internal static void Clear()
		{
			frozen = false;
			raw = null;
			byKey.Clear();
			byNumber.Clear();
			order.Clear();
		}

		/// <summary>ModCore <c>CivilizationTable.Clean</c>: ; = , @ become _.</summary>
		public static string Clean(string key) => (key ?? string.Empty).Replace(';', '_').Replace('=', '_').Replace(',', '_').Replace('@', '_');

		/// <summary>The host's number of a mod civilization, or -1.</summary>
		public static int NumberOf(ModCivilization civ) => civ != null && byKey.TryGetValue(Clean(civ.Key), out int n) ? n : -1;

		/// <summary>This computer's number -> the number sent: built-in unchanged; a civilization this computer lacks -> 0; not in the table -> its look-alike.</summary>
		public static int ToWire(int local)
		{
			if (local < ModCivilizations.FirstId || !Active) return local;
			ModCivilization civ = ModCivilizations.Find(local);
			if (civ == null) return 0;
			int n = NumberOf(civ);
			return n >= 0 ? n : (int)civ.LooksLike;
		}

		/// <summary>A received number -> this computer's number. Without a table: unchanged. A civilization this computer lacks -> 0 (Europe).</summary>
		public static int FromWire(int wire)
		{
			int local = Lookup(wire);
			if (local >= 0) return local;
			Debug.LogWarning($"[Mods] civilization number {wire} from the network is not a civilization this computer has; shown as Europe.");
			return 0;
		}

		/// <summary>The host's number -> this computer's number, or -1 when this computer does not have it.</summary>
		public static int Lookup(int wire)
		{
			if (wire < ModCivilizations.FirstId || !Active) return wire;
			if (byNumber.TryGetValue(wire, out string key))
			{
				IReadOnlyList<ModCivilization> civs = ModCivilizations.All;
				for (int i = 0; i < civs.Count; i++)
					if (Clean(civs[i].Key) == key) return civs[i].Id;
			}
			return -1;
		}

		/// <summary>This computer's number -> the host's number (for numbers put into shared data), or -1 when the table lacks it.</summary>
		public static int Number(int local)
		{
			if (local < ModCivilizations.FirstId || !Active) return local;
			ModCivilization civ = ModCivilizations.Find(local);
			return civ == null ? local : NumberOf(civ);
		}
	}
}
