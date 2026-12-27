using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Lobby presets (the same in the original-game mod): every lobby setting as one code
	/// <c>"DKP1:" + Base64(raw DEFLATE(UTF-8 lines "key=value\n" sorted ordinal by key))</c>.
	/// Keys: every registered lobby rule key with ModCore's text value (Toggle 1/0, Number / Choice invariant integer, Text raw) and the game's own
	/// host-editable lobby settings as <c>game.&lt;name&gt;</c> (game.timer 0 fast / 1 slow / 2 unlimited, game.multiMeteor, game.teams,
	/// game.wonderVictory as 1/0). In every value a backslash is written as <c>\\</c> and a line break as <c>\n</c>.
	/// Import: unknown keys ignored, missing keys left unchanged, values read and clamped like a lobby value; only by the host while the lobby
	/// settings are editable. Presets are files <c>&lt;persistentDataPath&gt;\presets\&lt;name&gt;.txt</c> holding the code; <c>_last.txt</c> is
	/// written when a match this computer hosts starts and, with "Restore my last settings when I host" (on by default), applied once when this
	/// computer opens a new Steam lobby (host and alone in it), as the mod does. Nothing here goes on the wire by itself: it only sets
	/// the rules (lobby data) and the game's lobby settings as the host's own clicks would.
	/// </summary>
	public static class ModPresets
	{
		public const string Prefix = "DKP1:";
		public const string LastName = "_last";
		public const string GamePrefix = "game.";

		/// <summary>The presets' own texts (no rules, never published).</summary>
		public static readonly ModIdentity Texts = new ModIdentity("dk-rebuild.presets", "Lobby presets", "1.0.0");

		/// <summary>The list of saved presets or the status changed.</summary>
		public static event Action Changed;

		/// <summary>The last result line (shown in the window).</summary>
		public static string Status { get; private set; } = string.Empty;

		private static bool installed;

		public static string Folder => Path.Combine(Application.persistentDataPath, "presets");

		internal static string T(string key, params object[] args) => BuiltInTexts.T(Texts, key, args);

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(Texts, "presets");
			ModLobby.Changed += TrackLobby;
			ModMatch.Started += OnMatchStarted;
			GameObject go = new GameObject("Built-in lobby presets") { hideFlags = HideFlags.HideAndDontSave };
			UnityEngine.Object.DontDestroyOnLoad(go);
			go.AddComponent<PresetsRestorer>();
		}

		private static void SetStatus(string text)
		{
			Status = text ?? string.Empty;
			ModEvents.Raise(Changed, "presets changed");
		}

		// ------------------------------------------------------------------ collect / apply

		private static GameState Game
		{
			get
			{
				GameState gs = ModMatch.Game;
				return gs != null ? gs : UnityEngine.Object.FindFirstObjectByType<GameState>();
			}
		}

		private static StartGame Start => UnityEngine.Object.FindFirstObjectByType<StartGame>(FindObjectsInactive.Include);

		/// <summary>The game's lobby settings can be changed by this computer now (the game host, lobby open, not a matchmaking lobby).</summary>
		public static bool GameEditable
		{
			get
			{
				if (ModLobby.RulesFrozen || ModLobby.MatchRunning) return false;
				GameState gs = Game;
				if (gs == null || gs.LobbySettings == null || !gs.IsOwner) return false;
				StartGame start = Start;
				return start == null || !start.isMatchmaking;
			}
		}

		/// <summary>The rules can be changed by this computer now (ModCore: the Steam lobby owner, or no Steam lobby; not frozen).</summary>
		public static bool RulesEditable => !ModLobby.RulesFrozen && (ModLobby.IsHost || !ModLobby.InLobby) && !InMatchmaking;

		private static bool InMatchmaking
		{
			get
			{
				StartGame start = Start;
				if (start != null && start.isMatchmaking) return true;
				return string.Equals(ModLobby.GetLobbyData("matchmaking"), "true", StringComparison.OrdinalIgnoreCase); // a quick-match lobby
			}
		}

		/// <summary>This computer may load / import (host, before the match).</summary>
		public static bool CanApply => RulesEditable && (Game == null || GameEditable);

		/// <summary>Every setting as key -> value text (not escaped).</summary>
		public static SortedDictionary<string, string> Collect()
		{
			SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.Ordinal);
			IReadOnlyList<ILobbyRule> rules = LobbyRules.All;
			for (int i = 0; i < rules.Count; i++)
			{
				try { values[rules[i].Key] = rules[i].LiveText ?? string.Empty; }
				catch (Exception e) { Debug.LogWarning("[Mods] presets: rule '" + rules[i].Key + "': " + e.Message); }
			}
			GameState gs = Game;
			LobbySettings s = gs != null ? gs.LobbySettings : null;
			if (s != null)
			{
				values[GamePrefix + "timer"] = ((int)s.timerSpeed.Value).ToString(CultureInfo.InvariantCulture);
				values[GamePrefix + "multiMeteor"] = s.multiMeteor != null && s.multiMeteor.Value ? "1" : "0";
				values[GamePrefix + "teams"] = s.teams.Value ? "1" : "0";
				values[GamePrefix + "wonderVictory"] = s.wonderVictory.Value ? "1" : "0";
			}
			// a match with fewer than two humans: the timer the host chose, not the Unlimited the game forced
			return forcedFrom.HasValue && s != null && s.timerSpeed.Value == LobbySettings.TimerSpeed.UNLIMITED ? WithTimer(values, forcedFrom) : values;
		}

		public sealed class ApplyResult
		{
			public int Applied, Unknown, Refused;
		}

		/// <summary>Sets every known key (rules through their own reader, game.* clamped); unknown keys are counted and ignored.</summary>
		public static ApplyResult Apply(IDictionary<string, string> values)
		{
			ApplyResult r = new ApplyResult();
			if (values == null) return r;
			GameState gs = Game;
			LobbySettings s = gs != null ? gs.LobbySettings : null;
			bool gameEditable = GameEditable;
			foreach (KeyValuePair<string, string> kv in values)
			{
				try
				{
					if (kv.Key.StartsWith(GamePrefix, StringComparison.Ordinal))
					{
						int known = ApplyGame(s, gameEditable, kv.Key.Substring(GamePrefix.Length), kv.Value);
						if (known > 0) r.Applied++;
						else if (known == 0) r.Refused++;
						else r.Unknown++;
						continue;
					}
					ILobbyRule rule = LobbyRules.Find(kv.Key);
					if (rule == null) { r.Unknown++; continue; }
					if (!rule.Editable || InMatchmaking) { r.Refused++; continue; }
					if (rule.LiveText == kv.Value) { r.Applied++; continue; } // already so (no lobby write)
					if (rule.TrySetText(kv.Value)) r.Applied++; else r.Refused++;
				}
				catch (Exception e)
				{
					r.Refused++;
					Debug.LogWarning("[Mods] presets: '" + kv.Key + "': " + e.Message);
				}
			}
			return r;
		}

		/// <summary>1 = applied, 0 = known but refused / unreadable, -1 = unknown key.</summary>
		private static int ApplyGame(LobbySettings s, bool editable, string name, string value)
		{
			switch (name)
			{
				case "timer":
				{
					if (s == null || !editable || !ReadGameInt(value, out int v)) return 0;
					LobbySettings.TimerSpeed speed = (LobbySettings.TimerSpeed)Math.Clamp(v, 0, 2);
					if (s.timerSpeed.Value != speed) s.timerSpeed.Value = speed;
					return 1;
				}
				case "multiMeteor":
				case "teams":
				case "wonderVictory":
				{
					if (s == null || !editable || !ReadGameInt(value, out int n)) return 0;
					bool b = n != 0;
					SettingSet.Setting<bool> setting = name == "multiMeteor" ? s.multiMeteor : name == "teams" ? s.teams : s.wonderVictory;
					if (setting == null) return 0;
					if (setting.Value != b) setting.Value = b;
					return 1;
				}
				default:
					return -1;
			}
		}

		// an integer, or true / false
		private static bool ReadGameInt(string raw, out int v)
		{
			if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return true;
			if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) { v = 1; return true; }
			return string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase);
		}

		// ------------------------------------------------------------------ the code

		public static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\n", "\\n");

		public static string Unescape(string s)
		{
			if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? string.Empty;
			StringBuilder sb = new StringBuilder(s.Length);
			for (int i = 0; i < s.Length; i++)
			{
				char c = s[i];
				if (c == '\\' && i + 1 < s.Length)
				{
					char n = s[i + 1];
					if (n == 'n') { sb.Append('\n'); i++; continue; }
					if (n == '\\') { sb.Append('\\'); i++; continue; }
				}
				sb.Append(c);
			}
			return sb.ToString();
		}

		/// <summary>The lines "key=value\n" (sorted ordinal by key, values escaped).</summary>
		public static string Lines(IDictionary<string, string> values)
		{
			List<string> keys = new List<string>(values.Keys);
			keys.Sort(StringComparer.Ordinal);
			StringBuilder sb = new StringBuilder();
			foreach (string k in keys) sb.Append(k).Append('=').Append(Escape(values[k])).Append('\n');
			return sb.ToString();
		}

		public static string Encode(IDictionary<string, string> values)
		{
			byte[] text = new UTF8Encoding(false).GetBytes(Lines(values));
			using MemoryStream output = new MemoryStream();
			using (DeflateStream deflate = new DeflateStream(output, System.IO.Compression.CompressionLevel.Optimal, true)) deflate.Write(text, 0, text.Length);
			return Prefix + Convert.ToBase64String(output.ToArray());
		}

		/// <summary>Reads a code (surrounding spaces / line breaks allowed); false with a reason when it is not one.</summary>
		public static bool TryDecode(string code, out SortedDictionary<string, string> values, out string error)
		{
			values = null;
			error = null;
			string c = (code ?? string.Empty).Trim();
			if (!c.StartsWith(Prefix, StringComparison.Ordinal))
			{
				error = "no " + Prefix + " prefix";
				return false;
			}
			string text;
			try
			{
				byte[] packed = Convert.FromBase64String(c.Substring(Prefix.Length).Trim());
				using MemoryStream input = new MemoryStream(packed);
				using DeflateStream inflate = new DeflateStream(input, CompressionMode.Decompress);
				using MemoryStream output = new MemoryStream();
				inflate.CopyTo(output);
				text = new UTF8Encoding(false).GetString(output.ToArray());
			}
			catch (Exception e)
			{
				error = e.Message;
				return false;
			}
			values = new SortedDictionary<string, string>(StringComparer.Ordinal);
			foreach (string line in text.Split('\n'))
			{
				if (line.Length == 0) continue;
				int eq = line.IndexOf('=');
				if (eq <= 0) continue;
				values[line.Substring(0, eq)] = Unescape(line.Substring(eq + 1).TrimEnd('\r'));
			}
			return true;
		}

		public static string Export() => Encode(Collect());

		/// <summary>Applies a code; the result line goes to <see cref="Status"/>.</summary>
		public static bool Import(string code, string loadedName = null)
		{
			if (!TryDecode(code, out SortedDictionary<string, string> values, out string _))
			{
				SetStatus(T("status.badCode"));
				return false;
			}
			if (!CanApply)
			{
				SetStatus(T("status.hostOnly"));
				return false;
			}
			ApplyResult r = Apply(values);
			StringBuilder sb = new StringBuilder(loadedName != null ? T("status.loaded", loadedName, r.Applied) : T("status.imported", r.Applied));
			if (r.Unknown > 0) sb.Append(' ').Append(T("status.ignored", r.Unknown));
			if (r.Refused > 0) sb.Append(' ').Append(T("status.refused", r.Refused));
			SetStatus(sb.ToString());
			DevLog.Info($"[Mods] presets: {(loadedName ?? "import")}: {r.Applied} applied, {r.Unknown} unknown, {r.Refused} refused.");
			return true;
		}

		public static void ExportToClipboard()
		{
			string code = Export();
			GUIUtility.systemCopyBuffer = code;
			SetStatus(T("status.exported", code.Length));
		}

		public static void ImportFromClipboard() => Import(GUIUtility.systemCopyBuffer);

		// ------------------------------------------------------------------ files

		/// <summary>ModCore's CleanName: letters, digits, spaces and - _ . ( ), at most 40, no leading '_' or '.'; empty when nothing is left.</summary>
		public static string CleanName(string name)
		{
			StringBuilder sb = new StringBuilder();
			foreach (char c in (name ?? string.Empty).Trim())
			{
				if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' || c == '(' || c == ')') sb.Append(c);
				if (sb.Length >= 40) break;
			}
			return sb.ToString().Trim().TrimStart('_', '.').Trim();
		}

		/// <summary>The saved presets, by name (without _last).</summary>
		public static List<string> List()
		{
			List<string> names = new List<string>();
			try
			{
				if (!Directory.Exists(Folder)) return names;
				foreach (string file in Directory.GetFiles(Folder, "*.txt"))
				{
					string n = Path.GetFileNameWithoutExtension(file);
					if (!n.StartsWith("_", StringComparison.Ordinal)) names.Add(n); // reserved
				}
			}
			catch (Exception e) { Debug.LogWarning("[Mods] presets: listing failed: " + e.Message); }
			names.Sort(StringComparer.OrdinalIgnoreCase);
			return names;
		}

		private static string PathOf(string name) => Path.Combine(Folder, name + ".txt");

		public static bool Save(string name)
		{
			string n = CleanName(name);
			if (n.Length == 0)
			{
				SetStatus(T("status.noName"));
				return false;
			}
			if (!Write(n, Export())) return false;
			SetStatus(T("status.saved", n));
			return true;
		}

		private static bool Write(string fileName, string code)
		{
			try
			{
				Directory.CreateDirectory(Folder);
				File.WriteAllText(PathOf(fileName), code + "\n", new UTF8Encoding(false));
				return true;
			}
			catch (Exception e)
			{
				SetStatus(T("status.error", e.Message));
				return false;
			}
		}

		public static bool Load(string name)
		{
			string code = ReadCode(CleanName(name));
			if (code == null)
			{
				SetStatus(T("status.noPreset"));
				return false;
			}
			return Import(code, name);
		}

		public static string ReadCode(string name)
		{
			try
			{
				if (string.IsNullOrEmpty(name)) return null;
				string p = PathOf(name);
				return File.Exists(p) ? File.ReadAllText(p) : null;
			}
			catch (Exception e)
			{
				Debug.LogWarning("[Mods] presets: reading failed: " + e.Message);
				return null;
			}
		}

		public static bool Delete(string name)
		{
			try
			{
				string clean = CleanName(name);
				string p = PathOf(clean);
				if (clean.Length == 0 || !File.Exists(p))
				{
					SetStatus(T("status.noPreset"));
					return false;
				}
				File.Delete(p);
				SetStatus(T("status.deleted", name));
				return true;
			}
			catch (Exception e)
			{
				SetStatus(T("status.error", e.Message));
				return false;
			}
		}

		// ------------------------------------------------------------------ "restore my last settings when I host"

		private static ModSettings Settings => SettingSets.Instance != null ? SettingSets.Instance.modSettings : null;

		public static bool RestoreLast
		{
			get
			{
				ModSettings s = Settings;
				return s == null || s.presetsRestoreLast.Value;
			}
			set
			{
				ModSettings s = Settings;
				if (s == null || s.presetsRestoreLast.Value == value) return;
				s.presetsRestoreLast.Value = value;
				try { SettingSets.Instance.Save(); }
				catch (Exception e) { Debug.LogWarning("[Mods] presets: saving the setting failed: " + e.Message); }
			}
		}

		private static ulong trackedLobby;
		private static bool enteredAsOwner;
		private static ulong restoredLobby;
		private static GameState restoredGame;

		// the first view of each Steam lobby: did this computer create it (owner at once), or join it / take it over later?
		private static void TrackLobby()
		{
			if (!ModLobby.InLobby)
			{
				trackedLobby = 0;
				return;
			}
			ulong id = ModLobby.Current.Value.Id.Value;
			if (id == trackedLobby) return;
			trackedLobby = id;
			enteredAsOwner = ModLobby.IsHost && ModLobby.Members.Count <= 1; // a lobby this computer just opened
		}

		/// <summary>
		/// First line of GameState.SpawnIslands (only the computer that makes the islands): the settings of a match this player hosts become the
		/// last used ones. A match taken over from another host never comes through here; a quick match or a solo game is not kept.
		/// </summary>
		internal static void IslandsSpawning()
		{
			if (ModLobby.RulesFrozen) return;
			try
			{
				GameState gs = Game;
				frozenTimer = gs != null && gs.LobbySettings != null ? gs.LobbySettings.timerSpeed.Value : (LobbySettings.TimerSpeed?)null;
				if (!ModLobby.IsHost || InMatchmaking) return;
				if (Write(LastName, Export())) DevLog.Info("[Mods] presets: last settings saved.");
			}
			catch (Exception e) { Debug.LogWarning("[Mods] presets: saving the last settings failed: " + e.Message); }
		}

		// GameState.StartGame sets the timer to Unlimited when fewer than two humans play. The lobby keeps that value for the next match, so the
		// host's own choice is remembered until the timer is changed by hand (or the lobby scene is made again).
		private static LobbySettings.TimerSpeed? frozenTimer, forcedFrom;
		private static SettingSet.Setting<LobbySettings.TimerSpeed> watchedTimer;

		/// <summary>The values with the timer the host chose.</summary>
		public static SortedDictionary<string, string> WithTimer(SortedDictionary<string, string> values, LobbySettings.TimerSpeed? chosen)
		{
			if (chosen.HasValue && values.ContainsKey(GamePrefix + "timer"))
				values[GamePrefix + "timer"] = ((int)chosen.Value).ToString(CultureInfo.InvariantCulture);
			return values;
		}

		/// <summary>After the game's StartGame set the timer: was it forced (the host had chosen another one)?</summary>
		private static void OnMatchStarted()
		{
			LobbySettings.TimerSpeed? before = frozenTimer;
			frozenTimer = null;
			GameState gs = ModMatch.Game;
			if (gs == null || gs.LobbySettings == null || !before.HasValue) return;
			SettingSet.Setting<LobbySettings.TimerSpeed> timer = gs.LobbySettings.timerSpeed;
			if (before.Value == LobbySettings.TimerSpeed.UNLIMITED || timer.Value != LobbySettings.TimerSpeed.UNLIMITED) return;
			WatchTimer(timer);
			forcedFrom = before;
		}

		private static void WatchTimer(SettingSet.Setting<LobbySettings.TimerSpeed> timer)
		{
			if (watchedTimer == timer) return;
			if (watchedTimer != null) watchedTimer.OnValueChanged -= TimerChanged;
			watchedTimer = timer;
			forcedFrom = null;
			if (timer != null) timer.OnValueChanged += TimerChanged;
		}

		private static void TimerChanged(LobbySettings.TimerSpeed _) => forcedFrom = null;

		/// <summary>Checked twice a second: a fresh lobby this computer hosts gets the last settings once.</summary>
		internal static void CheckRestore()
		{
			GameState gs = ModMatch.Game;
			if (watchedTimer != null && (gs == null || gs.LobbySettings == null || gs.LobbySettings.timerSpeed != watchedTimer)) WatchTimer(null);
			if (gs == null || gs == restoredGame || ModLobby.RulesFrozen || ModLobby.MatchRunning) return;
			if (!gs.IsOwner) return;
			StartGame start = Start;
			if (start == null || start.isMatchmaking) return;
			if (ModLobby.InLobby)
			{
				TrackLobby();
				ulong id = ModLobby.Current.Value.Id.Value;
				if (id == restoredLobby) { restoredGame = gs; return; }
				if (!ModLobby.IsHost || !enteredAsOwner) { restoredGame = gs; restoredLobby = id; return; } // joined or took over: not fresh
				restoredLobby = id;
			}
			else return; // no Steam lobby: a solo game, or a network game whose lobby is not known yet
			restoredGame = gs;
			if (!RestoreLast) return;
			string code = ReadCode(LastName);
			if (code == null || !TryDecode(code, out SortedDictionary<string, string> values, out string _)) return;
			ApplyResult r = Apply(values);
			SetStatus(T("status.restored", r.Applied));
			DevLog.Info($"[Mods] presets: last settings restored ({r.Applied} applied, {r.Unknown} unknown, {r.Refused} refused).");
		}
	}

	/// <summary>Runs <see cref="ModPresets.CheckRestore"/> twice a second (a string compare and two object tests when nothing is new).</summary>
	internal sealed class PresetsRestorer : MonoBehaviour
	{
		private float next;

		private void Update()
		{
			if (Time.unscaledTime < next) return;
			next = Time.unscaledTime + 0.5f;
			try { ModPresets.CheckRestore(); }
			catch (Exception e) { Debug.LogWarning("[Mods] presets: " + e.Message); }
		}
	}
}
