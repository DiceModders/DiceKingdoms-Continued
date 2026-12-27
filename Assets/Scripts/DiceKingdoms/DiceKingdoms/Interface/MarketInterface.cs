using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// Market panel: one button per BuildData.marketOffers entry; a click buys once (x5 with Shift, x10 with Ctrl).
	public class MarketInterface : SpecializedPanel
	{
		[SerializeField]
		[Header("References")]
		private ButtonIcon marketButtonPrefab;

		[SerializeField]
		private RectTransform marketButtonsHolder;

		[SerializeField]
		private ResourceIcons resourceIcons;

		private readonly Dictionary<BuildData.MarketOffer, ButtonIcon> buttons = new Dictionary<BuildData.MarketOffer, ButtonIcon>();

		private BuildData buildData;

		public const int CONTROL_MULTIPLIER = 10;

		public const int SHIFT_MULTIPLIER = 5;

		// Rebuild: tooltip components fetched once.
		private readonly Dictionary<BuildData.MarketOffer, HasToolTip> toolTips = new Dictionary<BuildData.MarketOffer, HasToolTip>();

		private Island Island => buildData.Island;

		public void Init(BuildInterface buildInterface)
		{
			buildData = buildInterface.Data;
			for (int i = 0; i < marketButtonsHolder.childCount; i++)
			{
				Destroy(marketButtonsHolder.GetChild(i).gameObject);
			}
			buttons.Clear();
			toolTips.Clear();
			BuildData.MarketOffer[] offers = buildData.marketOffers;
			for (int i = 0; i < offers.Length; i++)
			{
				BuildData.MarketOffer offer = offers[i];
				ButtonIcon button = Instantiate(marketButtonPrefab, marketButtonsHolder);
				button.Icon = resourceIcons[offer.resource];
				HasToolTip toolTip = button.GetComponent<HasToolTip>();
				toolTip.text = ToolTip(offer);
				button.onClick += () => Buy(offer, buildInterface);
				buttons[offer] = button;
				toolTips[offer] = toolTip;
			}
		}

		private void Buy(BuildData.MarketOffer offer, BuildInterface buildInterface)
		{
			BuildingSelector.BuildingOnIsland? selected = Selection;
			if (!selected.HasValue)
			{
				return;
			}
			Keyboard keyboard = Keyboard.current;
			int count = 1;
			if (keyboard != null)
			{
				if (keyboard.ctrlKey.isPressed)
				{
					count = CONTROL_MULTIPLIER;
				}
				else if (keyboard.shiftKey.isPressed)
				{
					count = SHIFT_MULTIPLIER;
				}
			}
			Building.Id marketId = selected.GetValueOrDefault().buildingId;
			for (int i = 0; i < count; i++)
			{
				buildData.BuyResource(marketId, offer.resource);
			}
			buildInterface.RefreshButtons();
		}

		// Interactable: ACTIVE, a market of the local player selected, affordable, not full, not placed this turn, active.
		public void RefreshButtons()
		{
			foreach (KeyValuePair<BuildData.MarketOffer, ButtonIcon> pair in buttons)
			{
				BuildData.MarketOffer offer = pair.Key;
				bool interactable = false;
				BuildingSelector.BuildingOnIsland? selected = Selection;
				if (buildData.turnPhase.State == PhaseState.ACTIVE && selected.HasValue
					&& selected.GetValueOrDefault().island.Owner == Player.LocalPlayer && buildData.CanAffordMarket(offer))
				{
					Building.Id id = selected.GetValueOrDefault().buildingId;
					if (!buildData.JustPlacedBuilding(id))
					{
						Building? market = selected.GetValueOrDefault().island.grid.GetBuilding(id);
						interactable = market.HasValue && market.GetValueOrDefault().Active;
					}
				}
				pair.Value.Interactable = interactable;
				toolTips[offer].text = ToolTip(offer);
			}
		}

		// Untranslated in the original.
		private StructuredText ToolTip(BuildData.MarketOffer offer)
		{
			ResourceAmount gain = Island.statistics.TradeFactor * offer.Result;
			return StructuredText.EMPTY + $"<size=130%>Buy {gain}<size=100%>\nCost: {offer.cost}\n";
		}

		protected override void OnSelectionChanged()
		{
			if (buildData != null)
			{
				RefreshButtons();
			}
		}

		// Everything the buttons and tooltips depend on. The original refreshed every frame while the panel was shown;
		// the rebuild refreshes when this changes (phase state, the selected market's state, storage, trade factor,
		// this turn's actions).
		private struct Inputs : System.IEquatable<Inputs>
		{
			public PhaseState state;
			public BuildingSelector.BuildingOnIsland? selection;
			public bool owned;
			public Disaster affectedByDisaster;
			public bool exists;
			public ResourceStorage storage;
			public int tradeFactor;
			public int actionCount;

			public bool Equals(Inputs other)
			{
				return state == other.state && owned == other.owned && exists == other.exists
					&& affectedByDisaster == other.affectedByDisaster && actionCount == other.actionCount
					&& selection.HasValue == other.selection.HasValue
					&& (!selection.HasValue || selection.GetValueOrDefault().Equals(other.selection.GetValueOrDefault()))
					&& storage.stored == other.storage.stored && storage.capacity == other.storage.capacity
					&& tradeFactor == other.tradeFactor;
			}
		}

		private Inputs lastInputs;

		private bool hasLastInputs;

		protected void OnEnable()
		{
			hasLastInputs = false;
		}

		protected void Update()
		{
			if (buildData == null)
			{
				return;
			}
			BuildingSelector.BuildingOnIsland? selected = Selection;
			Inputs inputs = new Inputs
			{
				state = buildData.turnPhase.State,
				selection = selected,
				storage = Island.statistics.Storage,
				tradeFactor = Island.statistics.TradeFactor,
				actionCount = buildData.State.Actions.Count
			};
			if (selected.HasValue)
			{
				BuildingSelector.BuildingOnIsland value = selected.GetValueOrDefault();
				inputs.owned = value.island.Owner == Player.LocalPlayer;
				Building? market = value.island.grid.GetBuilding(value.buildingId);
				inputs.exists = market.HasValue;
				inputs.affectedByDisaster = market.HasValue ? market.GetValueOrDefault().affectedByDisaster : null;
			}
			if (hasLastInputs && inputs.Equals(lastInputs))
			{
				return;
			}
			hasLastInputs = true;
			lastInputs = inputs;
			RefreshButtons();
		}
	}
}
