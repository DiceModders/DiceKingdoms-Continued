using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The texts of one mod in every language it has (ModCore <c>TextSet</c>): JSON
	/// <c>{ "key": { "en": "...", "uk": "..." } }</c> or <c>"key": "english"</c>; comments and trailing commas allowed.
	/// Lookup: exact language ("zh-CN"), base ("zh"), another variety of the base, English, then the key itself.
	/// </summary>
	public sealed class TextSet
	{
		/// <summary>Keys with this prefix translate a text hard-coded in the game's code, e.g. <c>"game:{0} tiles"</c>.</summary>
		public const string GameLiteralPrefix = "game:";

		/// <summary>Keys with this prefix replace one of the game's localization keys in the languages given.</summary>
		public const string GameKeyPrefix = "gamekey:";

		private readonly Dictionary<string, Dictionary<string, string>> texts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

		public string Source { get; internal set; } = string.Empty;

		public IEnumerable<string> Keys => texts.Keys;

		public int Count => texts.Count;

		public bool Has(string key) => key != null && texts.ContainsKey(key);

		/// <summary>The text in the current language (exact, base, English, then the key).</summary>
		public string Get(string key) => Get(key, ModTexts.Language);

		/// <summary>The text with values put in (<c>{0}</c>) and plural choices <c>{0:one|many}</c> / <c>{0:1|2-4|5+}</c> resolved.</summary>
		public string Format(string key, params object[] values)
		{
			string code = ModTexts.Language;
			string text = Get(key, code);
			if (values == null || values.Length == 0) return text;
			try
			{
				text = TextPlural.Resolve(text, UsedLanguage(key, code), values);
				return string.Format(CultureInfo.InvariantCulture, text, values);
			}
			catch (FormatException) { return text; }
		}

		/// <summary>The text for a language code (with English and the key as fallbacks).</summary>
		public string Get(string key, string language)
		{
			if (key == null) return string.Empty;
			if (texts.TryGetValue(key, out Dictionary<string, string> byLanguage) && ModTexts.Pick(byLanguage, language, true, out string text, out _)) return text;
			return key;
		}

		/// <summary>Only a text written for this language or its base: no English, no key.</summary>
		public bool TryGetOwn(string key, string language, out string text, out string usedLanguage)
		{
			text = null;
			usedLanguage = null;
			return key != null && texts.TryGetValue(key, out Dictionary<string, string> byLanguage)
				&& ModTexts.Pick(byLanguage, language, false, out text, out usedLanguage);
		}

		private string UsedLanguage(string key, string language) =>
			texts.TryGetValue(key, out Dictionary<string, string> byLanguage) && ModTexts.Pick(byLanguage, language, true, out _, out string used) ? used : "en";

		/// <summary>Lays another set over this one, key by key and language by language.</summary>
		public void Merge(TextSet over)
		{
			if (over == null) return;
			foreach (KeyValuePair<string, Dictionary<string, string>> kv in over.texts)
			{
				if (!texts.TryGetValue(kv.Key, out Dictionary<string, string> mine))
					texts[kv.Key] = mine = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (KeyValuePair<string, string> text in kv.Value) mine[text.Key] = text.Value;
			}
		}

		public void Set(string key, string language, string text)
		{
			if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(language) || string.IsNullOrEmpty(text)) return;
			if (!texts.TryGetValue(key, out Dictionary<string, string> byLanguage))
				texts[key] = byLanguage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			byLanguage[language] = text;
		}

		/// <summary>Parses the texts JSON (optionally the object <paramref name="section"/> of a bigger file).</summary>
		public static TextSet Parse(string json, string section = null, string source = "")
		{
			TextSet set = new TextSet { Source = source };
			object root = MiniJson.Parse(json);
			if (section != null)
			{
				if (!(root is Dictionary<string, object> outer) || !outer.TryGetValue(section, out root)) return set;
			}
			if (!(root is Dictionary<string, object> map)) throw new FormatException("the texts must be an object: { \"key\": { \"en\": \"...\" } }");
			foreach (KeyValuePair<string, object> entry in map)
			{
				Dictionary<string, string> byLanguage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (entry.Value is string english) byLanguage["en"] = english;
				else if (entry.Value is Dictionary<string, object> languages)
					foreach (KeyValuePair<string, object> l in languages)
						if (l.Value is string s && s.Length > 0) byLanguage[l.Key] = s;
				if (byLanguage.Count > 0) set.texts[entry.Key] = byLanguage;
			}
			return set;
		}
	}

	/// <summary>
	/// Texts of built-in features and plugins (ModCore <c>Texts</c>): sets by owner, rule / group title lookups, the current language,
	/// and the two clean override points into the game's own texts (LOCAL only, never on the wire):
	/// <c>gamekey:&lt;key&gt;</c> answers a game localization key (StructuredTextStaticReferences.LocalizeString) and
	/// <c>game:&lt;format&gt;</c> swaps a format written in the game's code (StructuredText.Builder.Add). Both are a single dictionary
	/// check while no set uses them.
	/// </summary>
	public static class ModTexts
	{
		private static readonly Dictionary<string, TextSet> byOwner = new Dictionary<string, TextSet>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, List<TextSet>> gameKeys = new Dictionary<string, List<TextSet>>(StringComparer.Ordinal);
		private static readonly Dictionary<string, List<TextSet>> literals = new Dictionary<string, List<TextSet>>(StringComparer.Ordinal);
		private static string language;
		private static bool listening;

		/// <summary>The language changed: redraw texts your screen holds.</summary>
		public static event Action LanguageChanged;

		/// <summary>The current language code ("en", "fr", "ru", "uk", "zh-CN", ...).</summary>
		public static string Language
		{
			get
			{
				if (language == null) Listen();
				return language ?? string.Empty;
			}
		}

		public static bool HasGameKeys => gameKeys.Count > 0 || civilizationTexts.Count > 0;

		public static bool HasLiterals => literals.Count > 0;

		private static void Listen()
		{
			if (!listening)
			{
				listening = true;
				LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
			}
			Locale locale = LocalizationSettings.HasSettings ? LocalizationSettings.SelectedLocale : null;
			language = locale != null ? locale.Identifier.Code ?? string.Empty : null;
		}

		private static void OnLocaleChanged(Locale locale)
		{
			string before = language;
			language = locale != null ? locale.Identifier.Code ?? string.Empty : string.Empty;
			if (before != language) ModEvents.Raise(LanguageChanged, "ModTexts.LanguageChanged");
		}

		/// <summary>Registers (or replaces) the texts of an owner; <c>gamekey:</c> / <c>game:</c> keys start answering the game's texts.</summary>
		public static TextSet Load(ModIdentity owner, string json, string looseOverrideJson = null)
		{
			if (owner == null) throw new ArgumentNullException(nameof(owner));
			TextSet set;
			try { set = TextSet.Parse(json, null, owner.Name); }
			catch (Exception e)
			{
				Debug.LogError("[Mods] texts of " + owner.Name + " could not be read: " + e.Message);
				set = new TextSet { Source = owner.Name };
			}
			if (!string.IsNullOrEmpty(looseOverrideJson))
			{
				try { set.Merge(TextSet.Parse(looseOverrideJson, null, owner.Name + " (override)")); }
				catch (Exception e) { Debug.LogWarning("[Mods] override texts of " + owner.Name + " were left out: " + e.Message); }
			}
			Add(owner, set);
			return set;
		}

		public static void Add(ModIdentity owner, TextSet set)
		{
			if (owner == null || set == null) return;
			byOwner[owner.Id] = set;
			foreach (string key in set.Keys)
			{
				if (key.StartsWith(TextSet.GameLiteralPrefix, StringComparison.Ordinal))
					AddTo(literals, key.Substring(TextSet.GameLiteralPrefix.Length).Trim(), set);
				else if (key.StartsWith(TextSet.GameKeyPrefix, StringComparison.Ordinal))
					AddTo(gameKeys, key.Substring(TextSet.GameKeyPrefix.Length).Trim(), set);
			}
		}

		private static void AddTo(Dictionary<string, List<TextSet>> map, string key, TextSet set)
		{
			if (key.Length == 0) return;
			if (!map.TryGetValue(key, out List<TextSet> list)) map[key] = list = new List<TextSet>(1);
			list.Remove(set);
			list.Insert(0, set); // the set added last answers first
		}

		public static TextSet Of(ModIdentity owner) => owner != null && byOwner.TryGetValue(owner.Id, out TextSet set) ? set : null;

		/// <summary>The owner's text for <paramref name="key"/> in the current language, else <paramref name="fallback"/>.</summary>
		public static string Lookup(ModIdentity owner, string key, string fallback)
		{
			TextSet set = Of(owner);
			if (set == null || !set.Has(key)) return fallback;
			string text = set.Get(key);
			return string.IsNullOrEmpty(text) || text == key ? fallback : text;
		}

		/// <summary>The first set that has the key (a group heading whose owner is unknown).</summary>
		public static string LookupAny(string key, string fallback)
		{
			foreach (TextSet set in byOwner.Values)
			{
				if (!set.Has(key)) continue;
				string text = set.Get(key);
				if (!string.IsNullOrEmpty(text) && text != key) return text;
			}
			return fallback;
		}

		/// <summary>One of the game's own texts by key in the current language; <paramref name="fallback"/> when missing.</summary>
		public static string Game(string key, string fallback = null)
		{
			DiceKingdoms.Interface.StructuredTextStaticReferences refs = DiceKingdoms.Interface.StructuredTextStaticReferences.instance;
			if (refs == null) return fallback ?? key;
			string text;
			try { text = refs.LocalizeString(key); }
			catch (Exception) { return fallback ?? key; }
			if (string.IsNullOrEmpty(text) || text == key || text.StartsWith("No translation found", StringComparison.Ordinal)) return fallback ?? key;
			return text;
		}

		private static readonly Dictionary<int, Dictionary<string, Dictionary<string, string>>> civilizationTexts = new Dictionary<int, Dictionary<string, Dictionary<string, string>>>();

		/// <summary>Game texts a mod civilization shows while the local player plays it (key -> language -> text; ModCore Civilizations.SetText).</summary>
		public static void SetCivilizationTexts(int civilization, Dictionary<string, Dictionary<string, string>> texts)
		{
			if (texts == null || texts.Count == 0) civilizationTexts.Remove(civilization);
			else civilizationTexts[civilization] = texts;
		}

		private static void PlayerSkinsCivilization(DiceKingdoms.Game.Player player, out int civ)
		{
			civ = -1;
			if (player == null) return;
			DiceKingdoms.Game.PlayerSkins skins = player.Skins;
			if (skins != null) civ = (int)skins.Civilization;
		}

		/// <summary>A <c>gamekey:</c> override for this game key in the current language (no English fallback: the game's own text stays).</summary>
		public static bool TryGameKey(string key, out string text)
		{
			text = null;
			if (key == null) return false;
			// ModCore CivilizationText: a mod civilization's own game texts while the local player plays it (Japan's unit names), English fallback
			if (civilizationTexts.Count > 0)
			{
				DiceKingdoms.Game.Player local = DiceKingdoms.Game.Player.LocalPlayer;
				PlayerSkinsCivilization(local, out int civ);
				if (civ > 4 && civilizationTexts.TryGetValue(civ, out Dictionary<string, Dictionary<string, string>> own)
					&& own.TryGetValue(key, out Dictionary<string, string> byLanguage) && Pick(byLanguage, Language, true, out text, out _))
					return true;
			}
			if (!gameKeys.TryGetValue(key, out List<TextSet> sets)) return false;
			string code = Language;
			string full = TextSet.GameKeyPrefix + key;
			for (int i = 0; i < sets.Count; i++)
				if (sets[i].TryGetOwn(full, code, out text, out _)) return true;
			return false;
		}

		/// <summary>A <c>game:</c> override of a format written in the game's code, with plurals resolved; the same formattable otherwise.</summary>
		public static FormattableString TranslateLiteral(FormattableString formattable)
		{
			if (formattable == null) return null;
			string format = formattable.Format;
			if (string.IsNullOrEmpty(format)) return formattable;
			string core = format.Trim(); // "\n{0} tiles" is the same text as "{0} tiles"
			if (!literals.TryGetValue(core, out List<TextSet> sets)) return formattable;
			string code = Language;
			string key = TextSet.GameLiteralPrefix + core;
			for (int i = 0; i < sets.Count; i++)
			{
				if (!sets[i].TryGetOwn(key, code, out string text, out string used)) continue;
				object[] values = formattable.GetArguments();
				text = TextPlural.Resolve(text, used, values);
				int at = format.IndexOf(core, StringComparison.Ordinal);
				return FormattableStringFactory.Create(format.Substring(0, at) + text + format.Substring(at + core.Length), values);
			}
			return formattable;
		}

		private static string BaseOf(string code)
		{
			int dash = code.IndexOf('-');
			return dash > 0 ? code.Substring(0, dash) : code;
		}

		/// <summary>Exact language, its base, another variety of the same base, then (with <paramref name="english"/>) English.</summary>
		internal static bool Pick(Dictionary<string, string> byLanguage, string code, bool english, out string text, out string used)
		{
			text = null;
			used = null;
			if (byLanguage == null) return false;
			if (!string.IsNullOrEmpty(code))
			{
				if (byLanguage.TryGetValue(code, out text)) { used = code; return true; }
				string baseCode = BaseOf(code);
				if (baseCode.Length != code.Length && byLanguage.TryGetValue(baseCode, out text)) { used = baseCode; return true; }
				foreach (KeyValuePair<string, string> kv in byLanguage)
				{
					if (kv.Key.IndexOf('-') > 0 && BaseOf(kv.Key).Equals(baseCode, StringComparison.OrdinalIgnoreCase))
					{
						text = kv.Value;
						used = kv.Key;
						return true;
					}
				}
			}
			if (english && byLanguage.TryGetValue("en", out text)) { used = "en"; return true; }
			return false;
		}
	}

	/// <summary>Plural choices <c>{n:one|many}</c> (ru / uk / be: 1 | 2-4 | 5+; zh ja ko tr vi th: one form; fr pt: n &lt;= 1 is singular).</summary>
	internal static class TextPlural
	{
		public static string Resolve(string text, string language, object[] values)
		{
			if (text == null || text.IndexOf('|') < 0) return text;
			StringBuilder sb = null;
			int last = 0;
			int i = 0;
			while (i < text.Length)
			{
				// {digits:form|form...} without nested braces
				if (text[i] == '{' && TryChoice(text, i, out int end, out int index, out int formsStart))
				{
					sb ??= new StringBuilder(text.Length);
					sb.Append(text, last, i - last);
					string[] forms = text.Substring(formsStart, end - formsStart).Split('|');
					long? n = index < (values?.Length ?? 0) ? WholeNumber(values[index]) : null;
					int form = n.HasValue ? Form(language, Math.Abs(n.Value)) : forms.Length - 1;
					sb.Append(forms[Math.Min(form, forms.Length - 1)]);
					i = last = end + 1;
					continue;
				}
				i++;
			}
			if (sb == null) return text;
			sb.Append(text, last, text.Length - last);
			return sb.ToString();
		}

		private static bool TryChoice(string text, int open, out int close, out int index, out int formsStart)
		{
			close = index = formsStart = 0;
			int i = open + 1;
			int start = i;
			while (i < text.Length && text[i] >= '0' && text[i] <= '9') i++;
			if (i == start || i >= text.Length || text[i] != ':') return false;
			if (!int.TryParse(text.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out index)) return false;
			formsStart = i + 1;
			bool bar = false;
			for (int j = formsStart; j < text.Length; j++)
			{
				char c = text[j];
				if (c == '{') return false;
				if (c == '|') bar = true;
				if (c == '}')
				{
					if (!bar) return false;
					close = j;
					return true;
				}
			}
			return false;
		}

		private static long? WholeNumber(object value) => value switch
		{
			int v => v,
			long v => v,
			short v => v,
			byte v => v,
			uint v => v,
			ushort v => v,
			sbyte v => v,
			_ => null
		};

		private static int Form(string language, long n)
		{
			string b = language ?? string.Empty;
			int dash = b.IndexOf('-');
			if (dash > 0) b = b.Substring(0, dash);
			switch (b.ToLowerInvariant())
			{
				case "ru":
				case "uk":
				case "be":
					if (n % 10 == 1 && n % 100 != 11) return 0;
					return n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14) ? 1 : 2;
				case "zh":
				case "ja":
				case "ko":
				case "tr":
				case "vi":
				case "th":
					return 0;
				case "fr":
				case "pt":
					return n <= 1 ? 0 : 1;
				default:
					return n == 1 ? 0 : 1;
			}
		}
	}

	/// <summary>
	/// A small JSON reader for texts files: objects, arrays, strings, numbers, true/false/null; // and /* */ comments and trailing commas
	/// are allowed (as ModCore's System.Text.Json options). Objects become Dictionary&lt;string, object&gt;.
	/// </summary>
	internal static class MiniJson
	{
		public static object Parse(string json)
		{
			if (json == null) throw new FormatException("no JSON");
			int i = 0;
			object value = ReadValue(json, ref i);
			Skip(json, ref i);
			if (i != json.Length) throw Error(json, i, "unexpected text after the value");
			return value;
		}

		private static object ReadValue(string s, ref int i)
		{
			Skip(s, ref i);
			if (i >= s.Length) throw Error(s, i, "a value is missing");
			char c = s[i];
			if (c == '{') return ReadObject(s, ref i);
			if (c == '[') return ReadArray(s, ref i);
			if (c == '"') return ReadString(s, ref i);
			if (ReadWord(s, ref i, "true")) return true;
			if (ReadWord(s, ref i, "false")) return false;
			if (ReadWord(s, ref i, "null")) return null;
			return ReadNumber(s, ref i);
		}

		private static Dictionary<string, object> ReadObject(string s, ref int i)
		{
			Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.Ordinal);
			i++; // {
			while (true)
			{
				Skip(s, ref i);
				if (i >= s.Length) throw Error(s, i, "'}' is missing");
				if (s[i] == '}') { i++; return map; }
				if (s[i] != '"') throw Error(s, i, "a key must be a string");
				string key = ReadString(s, ref i);
				Skip(s, ref i);
				if (i >= s.Length || s[i] != ':') throw Error(s, i, "':' is missing");
				i++;
				map[key] = ReadValue(s, ref i);
				Skip(s, ref i);
				if (i < s.Length && s[i] == ',') { i++; continue; }
				if (i < s.Length && s[i] == '}') { i++; return map; }
				throw Error(s, i, "',' or '}' is missing");
			}
		}

		private static List<object> ReadArray(string s, ref int i)
		{
			List<object> list = new List<object>();
			i++; // [
			while (true)
			{
				Skip(s, ref i);
				if (i >= s.Length) throw Error(s, i, "']' is missing");
				if (s[i] == ']') { i++; return list; }
				list.Add(ReadValue(s, ref i));
				Skip(s, ref i);
				if (i < s.Length && s[i] == ',') { i++; continue; }
				if (i < s.Length && s[i] == ']') { i++; return list; }
				throw Error(s, i, "',' or ']' is missing");
			}
		}

		private static string ReadString(string s, ref int i)
		{
			StringBuilder sb = new StringBuilder();
			i++; // "
			while (i < s.Length)
			{
				char c = s[i++];
				if (c == '"') return sb.ToString();
				if (c != '\\') { sb.Append(c); continue; }
				if (i >= s.Length) break;
				char e = s[i++];
				switch (e)
				{
					case '"': sb.Append('"'); break;
					case '\\': sb.Append('\\'); break;
					case '/': sb.Append('/'); break;
					case 'b': sb.Append('\b'); break;
					case 'f': sb.Append('\f'); break;
					case 'n': sb.Append('\n'); break;
					case 'r': sb.Append('\r'); break;
					case 't': sb.Append('\t'); break;
					case 'u':
						if (i + 4 > s.Length || !ushort.TryParse(s.AsSpan(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
							throw Error(s, i, "bad \\u escape");
						sb.Append((char)code);
						i += 4;
						break;
					default: throw Error(s, i, "bad escape");
				}
			}
			throw Error(s, i, "a string is not closed");
		}

		private static object ReadNumber(string s, ref int i)
		{
			int start = i;
			while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
			if (i == start) throw Error(s, i, "unexpected character");
			if (double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
			throw Error(s, start, "bad number");
		}

		private static bool ReadWord(string s, ref int i, string word)
		{
			if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
			i += word.Length;
			return true;
		}

		private static void Skip(string s, ref int i)
		{
			while (i < s.Length)
			{
				char c = s[i];
				if (char.IsWhiteSpace(c) || c == '﻿') { i++; continue; }
				if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
				{
					while (i < s.Length && s[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
				{
					int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
					i = end < 0 ? s.Length : end + 2;
					continue;
				}
				return;
			}
		}

		private static FormatException Error(string s, int at, string what)
		{
			int line = 1;
			for (int j = 0; j < at && j < s.Length; j++)
				if (s[j] == '\n') line++;
			return new FormatException($"JSON line {line}: {what}");
		}
	}
}
