using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Promo items granted by the game itself (AddPromoItem). An item definition opts in with the property
	/// "dice_kingdoms_drop_when" = a <see cref="DropWhen"/> name; Steam's promo rules decide eligibility.
	/// </summary>
	public struct SteamItemManualDrop
	{
		public enum DropWhen
		{
			GAME_START = 0,
			QUICK_MATCH_VICTORY = 1
		}

		public static class Constants
		{
			private const string PREFIX = "dice_kingdoms";

			public static readonly string DROP_WHEN = PREFIX + "_drop_when";
		}

		public DropWhen dropWhen;

		/// <summary>The drop rule of a definition, or null when it has none (or an unknown value).</summary>
		public static SteamItemManualDrop? FromSteamworks(InventoryDef definition)
		{
			if (Enum.TryParse(definition.GetProperty(Constants.DROP_WHEN), out DropWhen dropWhen))
				return new SteamItemManualDrop { dropWhen = dropWhen };
			return null;
		}

		/// <summary>Definitions the user is eligible for right now that drop at <paramref name="dropWhen"/> (never null).</summary>
		public static async Task<InventoryDef[]> GetEligible(DropWhen dropWhen)
		{
			// Offline start (rebuild only): no Steam, nothing eligible.
			if (!SteamClient.IsValid)
				return Array.Empty<InventoryDef>();
			await SteamInventory.EnsureDefinitionsLoadedAsync();
			Steamworks.Data.InventoryDefId[] ids = await SteamInventory.GetEligiblePromoItemDefinitionIDs();
			if (ids == null)
				return Array.Empty<InventoryDef>();

			List<InventoryDef> eligible = new List<InventoryDef>(ids.Length);
			for (int i = 0; i < ids.Length; i++)
			{
				InventoryDef definition = SteamInventory.FindDefinition(ids[i]);
				if (definition == null)
					continue;
				SteamItemManualDrop? drop = FromSteamworks(definition);
				if (drop.HasValue && drop.Value.dropWhen == dropWhen)
					eligible.Add(definition);
			}
			return eligible.ToArray();
		}
	}
}
