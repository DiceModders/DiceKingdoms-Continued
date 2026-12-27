using System;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// One technology of a tech tree: icon, tooltip, culture cost (coloured by affordability when learnable) and
	/// background / foreground sprites by state, learning availability and hover. Everything is applied when an
	/// input changes (the original polled the cost every frame and initialised on the next Update after pooling).
	/// </summary>
	public class TechnologySlot : MonoBehaviour, IPointerClickHandler, IEventSystemHandler, IPointerEnterHandler, IPointerExitHandler
	{
		private static readonly Color COST_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		private static readonly Color LORE_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		[Header("References")]
		[SerializeField]
		private Image icon;

		[SerializeField]
		private Image background;

		[SerializeField]
		private Image foreground;

		[SerializeField]
		private Image demoLockImage;

		[SerializeField]
		private Label costLabel;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private Sprite backgroundSpriteLearnt;

		[SerializeField]
		private Sprite backgroundSpriteLearnable;

		[SerializeField]
		private Sprite backgroundSpriteHovered;

		[SerializeField]
		private Sprite backgroundSpriteLocked;

		[SerializeField]
		private Sprite foregroundSpriteLearnt;

		[SerializeField]
		private Sprite foregroundSpriteLearnable;

		[SerializeField]
		private Sprite foregroundSpriteHovered;

		[SerializeField]
		private Sprite foregroundSpriteLocked;

		[SerializeField]
		private HooverCursor hooverCursor;

		[SerializeField]
		private HasToolTip toolTip;

		private TechnologyState state;

		private bool demoLocked;

		private bool learningAvailable;

		private bool hovered;

		private ResourceAmount storedResources;

		private StatefulText<(ResourceAmount owned, ResourceAmount cost, TechnologyState state)> costStateful;

		public TechnologyState State
		{
			get
			{
				return state;
			}
			set
			{
				if (state == value)
					return;
				state = value;
				UpdateSprites();
				UpdateCost();
			}
		}

		public bool DemoLocked
		{
			get
			{
				return demoLocked;
			}
			set
			{
				if (demoLocked == value)
					return;
				demoLocked = value;
				UpdateSprites();
			}
		}

		public bool LearningAvailable
		{
			get
			{
				return learningAvailable;
			}
			set
			{
				if (learningAvailable == value)
					return;
				learningAvailable = value;
				UpdateSprites();
				UpdateCost();
			}
		}

		public bool Hovered
		{
			get
			{
				return hovered;
			}
			set
			{
				if (hovered == value)
					return;
				hovered = value;
				UpdateSprites();
			}
		}

		public Technology Technology { get; set; }

		public ResourceAmount StoredResources
		{
			get
			{
				return storedResources;
			}
			set
			{
				storedResources = value;
				UpdateCost();
			}
		}

		public PlayerSkins PlayerSkins { get; set; }

		public PlayerColor PlayerColor { get; set; }

		public Action OnClick { get; set; }

		protected void Awake()
		{
			EnsureCostText();
		}

		/// <summary>Applies Technology, PlayerSkins and PlayerColor: tooltip, icon, sprites and cost.</summary>
		internal void Init()
		{
			toolTip.text = ToolTip();
			icon.sprite = Technology.Icon(PlayerSkins, PlayerColor);
			UpdateSprites();
			UpdateCost();
		}

		// Created on first use: a slot allocated under an inactive holder has not run Awake yet.
		private void EnsureCostText()
		{
			if (costStateful != null)
				return;
			costStateful = new StatefulText<(ResourceAmount owned, ResourceAmount cost, TechnologyState state)>(
				(ResourceAmount.ZERO, ResourceAmount.ZERO, state), CostText);
			costStateful.Bind(costLabel);
		}

		// Owned resources only count while learning is available (else zero, as in the original).
		private void UpdateCost()
		{
			if (Technology == null)
				return;
			EnsureCostText();
			ResourceAmount owned = learningAvailable ? storedResources : ResourceAmount.ZERO;
			costStateful.State = (owned, Technology.cost, state);
		}

		// Culture cost; when learnable it is green if affordable, red if not, else grey.
		private StructuredText CostText((ResourceAmount owned, ResourceAmount cost, TechnologyState state) value)
		{
			Color color = COST_COLOR;
			if (value.state == TechnologyState.LEARNABLE)
				color = value.owned >= value.cost ? colorPalette.GainColor : colorPalette.LossColor;
			return new StructuredText($"{color}{value.cost.culture}{DiceKingdoms.Game.Resource.CULTURE}{ITextElement.IStyle.IColor.End.INSTANCE}");
		}

		private void UpdateSprites()
		{
			Sprite backgroundSprite;
			Sprite foregroundSprite;
			switch (state)
			{
				case TechnologyState.LEARNT:
					backgroundSprite = backgroundSpriteLearnt;
					foregroundSprite = foregroundSpriteLearnt;
					break;
				case TechnologyState.LEARNABLE:
					bool hoveredLearnable = learningAvailable && hovered;
					backgroundSprite = hoveredLearnable ? backgroundSpriteHovered : backgroundSpriteLearnable;
					foregroundSprite = hoveredLearnable ? foregroundSpriteHovered : foregroundSpriteLearnable;
					break;
				case TechnologyState.LOCKED:
					backgroundSprite = backgroundSpriteLocked;
					foregroundSprite = foregroundSpriteLocked;
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			background.sprite = backgroundSprite;
			foreground.sprite = foregroundSprite;
			hooverCursor.enabled = state == TechnologyState.LEARNABLE && learningAvailable;
			demoLockImage.gameObject.SetActive(demoLocked);
		}

		private StructuredText ToolTip()
		{
			StructuredText.Builder builder = new StructuredText.Builder();
			string iconName = Technology.Icon(PlayerSkins, PlayerColor).name;
			ITextElement.Localized name = ITextElement.L(string.Format("technology.{0}.name", Technology.name));
			builder.Add($"<size=130%><sprite name=\"{iconName}\"> {name}<size=100%>\n");
			builder.Add($"{ITextElement.L(string.Format("technology.{0}.description", Technology.name))}\n");
			if (Technology is UnlockBuildingTechnology unlock)
				BuildingTypeToolTip(unlock.BuildingType, builder);
			return builder.Build();
		}

		private void BuildingTypeToolTip(BuildingType buildingType, StructuredText.Builder builder)
		{
			builder.Add($"<size=100%>{ITextElement.L("building.tooltip.cost", new StructuredText($"{buildingType.cost}").ToTextElement)}\n");
			if (buildingType.hasEffectDescription)
				builder.Add($"{ITextElement.L(string.Format("building.{0}.effect", buildingType.name))}\n");
			if (buildingType.storageCapacity != ResourceAmount.ZERO)
				builder.Add($"{ITextElement.L("building.tooltip.stores", new StructuredText($"{buildingType.storageCapacity}").ToTextElement)}\n");
			if (buildingType is BuildingTypeHousing housing)
			{
				builder.Add($"{ITextElement.L("building.tooltip.provide-dice")}\n");
				ResourceAmount[] yields = housing.possibleYields;
				for (int i = 0; i < yields.Length; i++)
					builder.Add($"• {yields[i]}\n");
			}
			if (buildingType is BuildingTypeProducerFixed producer)
				builder.Add($"Yields: {producer.yield}\n");
			if (buildingType is BuildingTypeTech)
				builder.Add($"{ITextElement.L("building.tooltip.unlocks-research")}\n");
			builder.Add($"{ITextElement.L("building.tooltip.health", new StructuredText($"{buildingType.health}").ToTextElement)}\n");
			ITextElement.Localized lore = ITextElement.L(string.Format("building.{0}.lore", buildingType.name));
			builder.Add($"<size=80%><i>{LORE_COLOR}{lore}{ITextElement.IStyle.IColor.End.INSTANCE}</i><size=100%>\n");
		}

		public void OnPointerClick(PointerEventData eventData)
		{
			OnClick?.Invoke();
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
			Hovered = true;
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			Hovered = false;
		}
	}
}
