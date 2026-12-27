using System;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace DiceKingdoms.Interface
{
	public class StructuredTextStaticReferences : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private SkinRegistry skinRegistry;

		[SerializeField]
		private PlayerColors playerColors;

		[SerializeField]
		private Disasters disasters;

		[Header("Localization")]
		[SerializeField]
		private LocalizationSettings localizationSettings;

		[SerializeField]
		private TableReference localizationStringTable;

		// Set while enabled (OnEnable / OnDisable).
		public static StructuredTextStaticReferences instance;

		public BuildingTypes BuildingTypes => buildingTypes;

		public PlayerColors PlayerColors => playerColors;

		public Disasters Disasters => disasters;

		public PlayerSkins DefaultSkins { get; private set; }

		public PlayerColor DefaultColor { get; private set; }

		public LocalizationSettings LocalizationSettings => localizationSettings;

		public string LocalizeString(string key)
		{
			// Built-in mods: a "gamekey:" text of a feature in the current language (local only; one dictionary check when none).
			if (DiceKingdoms.Mods.ModTexts.HasGameKeys && DiceKingdoms.Mods.ModTexts.TryGameKey(key, out string modText))
				return modText;
			return localizationSettings.GetStringDatabase().GetLocalizedString(
				localizationStringTable, key, null, FallbackBehavior.UseProjectSettings, Array.Empty<object>());
		}

		private void Awake()
		{
			DefaultSkins = new PlayerSkins(Civilization.EUROPE, skinRegistry);
			DefaultColor = playerColors.Colors[0];
		}

		private void OnEnable()
		{
			instance = this;
		}

		private void OnDisable()
		{
			if (instance == this)
				instance = null;
		}
	}
}
