using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using Steamworks;
using Utility.Inspector;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Gameplay effect of a Steam item, read from its definition: "dice_kingdoms_unlocks_civilization" =
	/// a <see cref="Civilization"/> name.
	/// </summary>
	[Serializable]
	public struct SteamItemEffect
	{
		[Serializable]
		public struct UnlocksCivilization
		{
			public Civilization civilization;
		}

		public static class Constants
		{
			public const string PREFIX = "dice_kingdoms";

			public static readonly string UNLOCKS_CIVILIZATION = PREFIX + "_unlocks_civilization";
		}

		public Opt<UnlocksCivilization> unlocksCivilizationOpt;

		/// <summary>Item definition properties for this effect (tooling: item schema export).</summary>
		public Dictionary<string, object> ToSteamworks
		{
			get
			{
				Dictionary<string, object> properties = new Dictionary<string, object>();
				UnlocksCivilization? unlocks = unlocksCivilizationOpt;
				if (unlocks.HasValue)
					properties[Constants.UNLOCKS_CIVILIZATION] = unlocks.Value.civilization.ToString();
				return properties;
			}
		}

		public static SteamItemEffect FromSteamworks(InventoryDef definition)
		{
			SteamItemEffect effect = default;
			if (Enum.TryParse(definition.GetProperty(Constants.UNLOCKS_CIVILIZATION), out Civilization civilization))
				effect.unlocksCivilizationOpt = new UnlocksCivilization { civilization = civilization };
			return effect;
		}
	}
}
