using System;
using System.Collections.Generic;
using System.IO;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Utility.Input;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Civilization store (Steam Inventory item store). Lists every definition sold for money (price category)
	/// or for gold only (exchange recipe of gold). Buying with gold crafts the item from owned gold stacks after
	/// a confirmation; buying with money starts a Steam purchase. Opening the store also converts owned gold
	/// packs (11002) into the gold bundle (12002). The items' pictures are part of the game (Resources/Store),
	/// nothing is downloaded for them.
	/// </summary>
	public class Store : ToggleableWindow
	{
		[Header("References")]
		[SerializeField]
		private StoreEntry storeEntryPrefab;

		[SerializeField]
		private Transform storeEntriesHolder;

		[SerializeField]
		private BaseButton closeButton;

		[SerializeField]
		private InputActionReference closeAction;

		[SerializeField]
		private ConfirmModal confirmModal;

		[SerializeField]
		private Label detailsTitleLabel;

		[SerializeField]
		private Image detailsImage;

		[SerializeField]
		private Image buyImage;

		[SerializeField]
		private ButtonLabel buyGoldButton;

		[SerializeField]
		private GameObject orLabel;

		[SerializeField]
		private ButtonLabel buyMoneyButton;

		private const string STORE_IMAGES_PROPERTY = "store_images";

		private const string PICTURES = "Store/";

		private StoreEntry selected;

		private Action<InventoryResult> onInventoryUpdated;

		private Action buyWithGold;

		private Action buyWithMoney;

		/// <summary>Gold price of the selected entry (set by Refresh, used by the gold purchase).</summary>
		private int selectedGoldPrice;

		public StoreEntry Selected
		{
			get => selected;
			set
			{
				if (selected == value)
					return;
				StoreEntry previous = selected;
				selected = value;
				if (previous != null)
					previous.RefreshOrnament();
				if (value != null)
					value.RefreshOrnament();
				Refresh();
			}
		}

		protected void OnEnable()
		{
			onInventoryUpdated ??= _ => Refresh();
			buyWithGold ??= ConfirmBuyWithGold;
			buyWithMoney ??= BuyWithMoney;
			Load();
			closeButton.onClick += Close;
			closeAction.action.AddCallback(InputClose);
			SteamInventory.OnInventoryUpdated += onInventoryUpdated;
		}

		protected void OnDisable()
		{
			closeButton.onClick -= Close;
			closeAction.action.RemoveCallback(InputClose);
			SteamInventory.OnInventoryUpdated -= onInventoryUpdated;
		}

		private void Clear()
		{
			Selected = null;
			for (int i = 0; i < storeEntriesHolder.childCount; i++)
				Destroy(storeEntriesHolder.GetChild(i).gameObject);
		}

		/// <summary>Sold for money (price category) or by a gold-only exchange recipe.</summary>
		private bool CanBeBought(InventoryDef definition)
		{
			if (!string.IsNullOrWhiteSpace(definition.PriceCategory))
				return true;
			InventoryRecipe[] recipes = definition.GetRecipes();
			if (recipes == null)
				return false;
			for (int r = 0; r < recipes.Length; r++)
			{
				InventoryRecipe.Ingredient[] ingredients = recipes[r].Ingredients;
				bool goldOnly = true;
				for (int i = 0; i < ingredients.Length && goldOnly; i++)
					goldOnly = ingredients[i].DefinitionId == SteamItemIds.GOLD;
				if (goldOnly)
					return true;
			}
			return false;
		}

		/// <summary>
		/// Shows an item's picture. Steam's item list gives a web address; the picture is the game's own copy with that file name. No address or no
		/// copy: nothing is shown.
		/// </summary>
		public static void LoadImage(string url, Image image)
		{
			Sprite picture = null;
			if (!string.IsNullOrEmpty(url))
			{
				picture = Resources.Load<Sprite>(PICTURES + Path.GetFileNameWithoutExtension(url));
				if (picture == null)
					Debug.LogWarning("Store picture missing in the game: " + url);
			}
			image.sprite = picture;
			image.enabled = picture != null;
		}

		/// <summary>Rebuilds the entry list, then converts owned gold packs into the gold bundle.</summary>
		private async void Load()
		{
			Clear();
			// Offline start (rebuild only): no Steam inventory to list.
			if (!SteamClient.IsValid)
				return;
			await SteamInventory.EnsureDefinitionsLoadedAsync();
			await SteamInventory.RequestPricesAsync();
			if (!isActiveAndEnabled)
				return;

			InventoryDef[] definitions = SteamInventory.Definitions;
			if (definitions != null)
			{
				for (int i = 0; i < definitions.Length; i++)
				{
					InventoryDef definition = definitions[i];
					if (!CanBeBought(definition))
						continue;
					StoreEntry entry = Instantiate(storeEntryPrefab, storeEntriesHolder);
					entry.Store = this;
					entry.Definition = definition;
					if (selected == null)
						Selected = entry;
				}
			}

			InventoryItem[] items = SteamInventory.Items;
			if (items == null)
				return;
			List<InventoryItem> goldPacks = new List<InventoryItem>();
			for (int i = 0; i < items.Length; i++)
				if (items[i].DefId.Value == SteamItemIds.GOLD_PACK)
					goldPacks.Add(items[i]);
			InventoryDef bundle = SteamInventory.FindDefinition(SteamItemIds.GOLD_PACK_BUNDLE);
			for (int i = 0; i < goldPacks.Count; i++)
				await SteamInventory.CraftItemAsync(new[] { goldPacks[i] }, bundle);
		}

		/// <summary>Details panel and buy buttons of the selected entry.</summary>
		private void Refresh()
		{
			if (selected == null)
			{
				buyGoldButton.gameObject.SetActive(false);
				orLabel.SetActive(false);
				buyMoneyButton.gameObject.SetActive(false);
				return;
			}

			InventoryDef definition = selected.Definition;
			bool owned = false;
			int gold = 0;
			InventoryItem[] items = SteamInventory.Items;
			if (items != null)
			{
				for (int i = 0; i < items.Length; i++)
				{
					int defId = items[i].DefId.Value;
					if (defId == definition.Id)
						owned = true;
					if (defId == SteamItemIds.GOLD)
						gold += items[i].Quantity;
				}
			}

			detailsTitleLabel.SetText(new StructuredText($"{definition.Name}"));
			LoadImage(definition.IconUrlLarge, buyImage);
			string images = definition.GetProperty(STORE_IMAGES_PROPERTY);
			string[] imageUrls = images?.Split(';', StringSplitOptions.RemoveEmptyEntries);
			LoadImage(imageUrls != null && imageUrls.Length != 0 ? imageUrls[0] : null, detailsImage);

			int? goldPriceOpt = selected.goldPriceOpt;
			if (goldPriceOpt.HasValue)
			{
				selectedGoldPrice = goldPriceOpt.Value;
				buyGoldButton.gameObject.SetActive(true);
				buyGoldButton.Interactable = !owned && selectedGoldPrice <= gold;
				buyGoldButton.label.SetText(new StructuredText($"{selectedGoldPrice}{Resource.GOLD}"));
				buyGoldButton.onClick = buyWithGold;
			}
			else
			{
				buyGoldButton.gameObject.SetActive(false);
			}

			if (string.IsNullOrWhiteSpace(definition.PriceCategory))
			{
				buyMoneyButton.gameObject.SetActive(false);
			}
			else
			{
				buyMoneyButton.gameObject.SetActive(true);
				buyMoneyButton.Interactable = !owned;
				buyMoneyButton.label.SetText(new StructuredText($"{definition.LocalPriceFormatted}"));
				buyMoneyButton.onClick = buyWithMoney;
			}

			orLabel.SetActive(buyGoldButton.gameObject.activeSelf && buyMoneyButton.gameObject.activeSelf);
		}

		private void ConfirmBuyWithGold()
		{
			if (selected == null)
				return;
			ITextElement.Array price = ITextElement.T($"{selectedGoldPrice}{Resource.GOLD}");
			ITextElement.Array name = ITextElement.T($"{selected.Definition.Name}");
			StructuredText description = new StructuredText($"{ITextElement.L("main-menu.store.confirm-gold", price, name)}");
			confirmModal.OpenConfirm(StructuredText.EMPTY, description, null, BuyWithGold, null);
		}

		/// <summary>Crafts the selected item from just enough owned gold (last stack split).</summary>
		private async void BuyWithGold()
		{
			if (selected == null)
				return;
			InventoryDef target = selected.Definition;
			int price = selectedGoldPrice;
			InventoryResult? result = await SteamInventory.GetAllItemsAsync();
			if (!result.HasValue)
				return;
			InventoryItem[] items = result.Value.GetItems();
			List<InventoryItem.Amount> inputs = new List<InventoryItem.Amount>();
			int total = 0;
			for (int i = 0; i < items.Length && total < price; i++)
			{
				if (items[i].DefId.Value != SteamItemIds.GOLD)
					continue;
				int take = Math.Min(items[i].Quantity, price - total);
				inputs.Add(new InventoryItem.Amount { Item = items[i], Quantity = take });
				total += take;
			}
			if (total < price)
			{
				Debug.LogWarning("Failed buying with gold: not enough gold");
				return;
			}
			await SteamInventory.CraftItemAsync(inputs.ToArray(), target);
		}

		private async void BuyWithMoney()
		{
			if (selected == null)
				return;
			Steamworks.Data.InventoryPurchaseResult? purchase = await SteamInventory.StartPurchaseAsync(new[] { selected.Definition });
			if (purchase.HasValue && purchase.Value.Result == Result.OK)
				Debug.Log("Purchase starting");
			else
				Debug.LogWarning(string.Format("Purchase failed: {0}", purchase.HasValue ? purchase.Value.Result : (Result?)null));
		}

		private void InputClose(InputAction.CallbackContext context)
		{
			if (context.performed)
				Close();
		}
	}
}
