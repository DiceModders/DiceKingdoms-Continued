using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Startup locale from the Steam client language: only while Steam runs; unknown
	/// languages map to English. Rebuild difference: "ukrainian" maps to the Ukrainian locale (the original sent Ukrainian
	/// Steam clients to Russian; the built-in translation replaces the DiceKingdoms Ukrainian mod's startup fix).
	/// </summary>
	[Serializable]
	[DisplayName("Steam Locale Selector", null)]
	public class SteamLocaleSelector : IStartupLocaleSelector
	{
		private const string FALLBACK = "en";

		private Dictionary<string, string> steamLanguageToLocale;

		// Built on first use: this object is created by Unity's managed-reference serialization (field initializers are not relied on).
		private static Dictionary<string, string> CreateMap() => new Dictionary<string, string>
		{
			{ "english", "en" },
			{ "schinese", "zh" },
			{ "tchinese", "zh" },
			{ "french", "fr" },
			{ "russian", "ru" },
			{ "ukrainian", "uk" } // original: "ru"
		};

		public Locale GetStartupLocale(ILocalesProvider availableLocales)
		{
			if (!SteamClient.IsValid)
				return null;
			steamLanguageToLocale ??= CreateMap();
			string gameLanguage = SteamApps.GameLanguage;
			string mapped = gameLanguage != null && steamLanguageToLocale.TryGetValue(gameLanguage, out string code) ? code : FALLBACK;
			Locale locale = availableLocales.GetLocale(mapped);
			Debug.Log("Selecting Steam Locale: GameLanguage=" + gameLanguage + " Mapped=" + mapped + " Locale=" + (locale != null ? locale.LocaleName : "<missing>"));
			return locale;
		}
	}
}
