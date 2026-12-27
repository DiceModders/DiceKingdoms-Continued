using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// One store item: icon, gold price (exchange recipe made only of gold), owned state, hover / selected ornament.
	/// The ornament updates on hover and selection changes (the original re-applied it every frame).
	/// </summary>
	public class StoreEntry : MonoBehaviour, IPointerClickHandler, IEventSystemHandler, IPointerEnterHandler, IPointerExitHandler
	{
		private static readonly Color OWNED_TINT = new Color(0.5f, 0.5f, 0.5f, 1f);

		[SerializeField]
		[Header("References")]
		private HasToolTip toolTip;

		[SerializeField]
		private Image mainImage;

		[SerializeField]
		private Label priceLabel;

		[SerializeField]
		private GameObject ownedVisual;

		[SerializeField]
		private Image ornamentImage;

		[SerializeField]
		private Sprite hoverOrnamentSprite;

		[SerializeField]
		private Sprite selectedOrnamentSprite;

		private InventoryDef definition;

		public int? goldPriceOpt;

		public InventoryDef Definition
		{
			get => definition;
			set
			{
				if (definition == value)
					return;
				definition = value;
				Build();
			}
		}

		public Store Store { get; set; }

		public bool Selected => Store != null && Store.Selected == this;

		public bool Hovered { get; private set; }

		protected void OnEnable()
		{
			SteamInventory.OnInventoryUpdated += OnInventoryUpdated;
			RefreshOrnament();
		}

		protected void OnDisable()
		{
			SteamInventory.OnInventoryUpdated -= OnInventoryUpdated;
		}

		/// <summary>Sum of a gold-only exchange recipe, or null when the item cannot be bought with gold.</summary>
		private int? GoldPrice(InventoryDef definition)
		{
			InventoryRecipe[] recipes = definition.GetRecipes();
			if (recipes == null)
				return null;
			for (int r = 0; r < recipes.Length; r++)
			{
				InventoryRecipe.Ingredient[] ingredients = recipes[r].Ingredients;
				bool goldOnly = true;
				int sum = 0;
				for (int i = 0; i < ingredients.Length; i++)
				{
					if (ingredients[i].DefinitionId != SteamItemIds.GOLD)
					{
						goldOnly = false;
						break;
					}
					sum += ingredients[i].Count;
				}
				if (goldOnly)
					return sum;
			}
			return null;
		}

		private void Build()
		{
			goldPriceOpt = GoldPrice(definition);
			Store.LoadImage(definition.IconUrlLarge, mainImage);
			priceLabel.SetText(goldPriceOpt.HasValue
				? new StructuredText($"{goldPriceOpt.Value}{Resource.GOLD}")
				: StructuredText.EMPTY);
			toolTip.text = new StructuredText($"{definition.Name}\n{definition.Description}");
			Refresh();
		}

		private void OnInventoryUpdated(InventoryResult result) => Refresh();

		/// <summary>Owned items are greyed, show the owned badge and hide the price.</summary>
		private void Refresh()
		{
			if (definition == null)
				return;
			bool owned = false;
			InventoryItem[] items = SteamInventory.Items;
			if (items != null)
			{
				int id = definition.Id;
				for (int i = 0; i < items.Length && !owned; i++)
					owned = items[i].DefId.Value == id;
			}
			mainImage.color = owned ? OWNED_TINT : Color.white;
			ownedVisual.SetActive(owned);
			priceLabel.gameObject.SetActive(!owned);
		}

		/// <summary>Ornament shown when hovered or selected; the selected sprite wins.</summary>
		internal void RefreshOrnament()
		{
			bool selected = Selected;
			ornamentImage.gameObject.SetActive(selected || Hovered);
			ornamentImage.sprite = selected ? selectedOrnamentSprite : hoverOrnamentSprite;
		}

		public void OnPointerClick(PointerEventData eventData)
		{
			Store.Selected = this;
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
			Hovered = true;
			RefreshOrnament();
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			Hovered = false;
			RefreshOrnament();
		}
	}
}
