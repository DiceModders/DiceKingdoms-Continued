using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using Steamworks;

namespace DiceKingdoms.Game
{
	/// <summary>What a player owns from Steam Inventory (the civilizations they may play).</summary>
	public readonly struct PlayerInventory
	{
		/// <summary>Used when nothing is unlocked: the default civilization only.</summary>
		public static readonly PlayerInventory FALLBACK = new PlayerInventory(new Civilization[1]);

		/// <summary>
		/// Rebuild rule: every built-in civilization is free for every player of a game this computer
		/// hosts (solo, own lobby, its AIs, and original-game players who join). Hosts decide civilizations (Player.NetworkStart /
		/// NextCivilization run on the server, the choice travels in the existing <c>skins</c> NetworkedVar), so nothing on the wire
		/// changes. As a client of an original-game host the host's own view of the Steam inventory still decides.
		/// </summary>
		public static readonly PlayerInventory ALL = new PlayerInventory(new[]
		{
			Civilization.EUROPE, Civilization.MIDDLE_EAST, Civilization.VIKING, Civilization.ANCIENT, Civilization.MAYA
		});

		public Civilization[] UnlockedCivilizations { get; }

		public PlayerInventory(Civilization[] unlockedCivilizations)
		{
			// An empty list falls back to the default civilization, like the original.
			UnlockedCivilizations = unlockedCivilizations.Length == 0 ? FALLBACK.UnlockedCivilizations : unlockedCivilizations;
		}

		/// <summary>Civilizations unlocked by the given items, distinct, in first-seen order.</summary>
		public static PlayerInventory FromSteamworks(InventoryItem[] items)
		{
			items ??= Array.Empty<InventoryItem>();
			var civilizations = new List<Civilization>(4);
			for (int i = 0; i < items.Length; i++)
			{
				var effect = SteamItemEffect.FromSteamworks(items[i].Def).unlocksCivilizationOpt;
				if (effect.hasValue && !civilizations.Contains(effect.value.civilization))
					civilizations.Add(effect.value.civilization);
			}
			return new PlayerInventory(civilizations.ToArray());
		}
	}
}
