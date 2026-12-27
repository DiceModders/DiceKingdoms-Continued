using System;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace DiceKingdoms.Meta
{
	[Serializable]
	public class GameSettings : SettingSet
	{
		public enum Language
		{
			STEAM_DEFAULT = 0,
			ENGLISH = 1,
			FRENCH = 2,
			CHINESE_SIMPLIFIED = 3,
			RUSSIAN = 4,
			GERMAN = 5,
			// Rebuild (built-in Ukrainian translation): the value the DiceKingdoms Ukrainian mod uses in the shared game.json,
			// so both games agree. Local only (a language never travels on the wire).
			UKRAINIAN = 6
		}

		[InspectorName("language")]
		[UsedImplicitly]
		[Header("interface")]
		public Setting<Language> language;

		public GameSettings()
		{
			language = new Setting<Language>(ApplyLanguage);
		}

		// STEAM_DEFAULT resets the localization state so the startup selectors pick the locale again.
		private static void ApplyLanguage(Language value)
		{
			if (value == Language.STEAM_DEFAULT)
			{
				LocalizationSettings.Instance.ResetState();
				return;
			}
			SystemLanguage systemLanguage = value switch
			{
				Language.ENGLISH => SystemLanguage.English,
				Language.FRENCH => SystemLanguage.French,
				Language.CHINESE_SIMPLIFIED => SystemLanguage.Chinese,
				Language.RUSSIAN => SystemLanguage.Russian,
				Language.GERMAN => SystemLanguage.German,
				Language.UKRAINIAN => SystemLanguage.Ukrainian,
				_ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
			};
			LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(systemLanguage);
		}
	}
}
