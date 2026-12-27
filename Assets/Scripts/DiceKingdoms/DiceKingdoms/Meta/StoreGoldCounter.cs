using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>Owned Steam gold ("{count} {gold icon}"), with a "civilization collection" title in the main menu.</summary>
	public class StoreGoldCounter : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Label countLabel;

		[SerializeField]
		private bool isMainMenu;

		private StatefulText<int> countState;

		protected void Awake()
		{
			countState = new StatefulText<int>(0, Render);
			countState.Bind(countLabel);
		}

		protected void OnEnable()
		{
			SteamInventory.OnInventoryUpdated += OnInventoryUpdated;
			OnInventoryUpdated();
		}

		protected void OnDisable()
		{
			SteamInventory.OnInventoryUpdated -= OnInventoryUpdated;
		}

		private void OnInventoryUpdated(InventoryResult result) => OnInventoryUpdated();

		private void OnInventoryUpdated()
		{
			InventoryItem[] items = SteamInventory.Items;
			if (items == null)
				return;
			int gold = 0;
			for (int i = 0; i < items.Length; i++)
				if (items[i].DefId.Value == SteamItemIds.GOLD)
					gold += items[i].Quantity;
			countState.State = gold;
		}

		private StructuredText Render(int count)
		{
			StructuredText prefix = isMainMenu
				? new StructuredText($"{ITextElement.L("main-menu.left-buttons.civilization-collection")}\n")
				: StructuredText.EMPTY;
			return new StructuredText($"{prefix.ToTextElement}{count} {Resource.GOLD}");
		}
	}
}
