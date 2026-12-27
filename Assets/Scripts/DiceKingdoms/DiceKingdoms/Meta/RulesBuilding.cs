using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// One building card of the Rules window: icon in the selected civilization's skin, dice and inhabitant icons
	/// (housing), name, common information (cost, health, pillage reward, lore) and effects (storage, yield,
	/// effect description, tower range and attack speed). Rendered on enable and when the civilization changes.
	/// </summary>
	public class RulesBuilding : MonoBehaviour
	{
		private static readonly Color LORE_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		[Header("References")]
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Image buildingIcon;

		[SerializeField]
		private Image diceIcon;

		[SerializeField]
		private Image inhabitantIcon;

		[SerializeField]
		private Label nameLabel;

		[SerializeField]
		private Label commonInformationLabel;

		[SerializeField]
		private Label effectsLabel;

		[SerializeField]
		[Header("Selection")]
		private BuildingTypeName buildingName;

		private Rules rules;

		private HasToolTip diceToolTip;

		// What the card shows now. Its content only depends on these, so re-enabling with the same skin is free.
		private BuildingType builtType;

		private Civilization builtCivilization;

		private PlayerColor builtColor;

		private BuildingType BuildingType
		{
			set
			{
				PlayerSkins skins = rules.Skins;
				if (skins == null || value == null)
					return;
				PlayerColor color = rules.PlayerColor;
				if (value == builtType && skins.Civilization == builtCivilization && color == builtColor)
					return;
				builtType = value;
				builtCivilization = skins.Civilization;
				builtColor = color;

				buildingIcon.sprite = skins.GetBuildingVisualPrefab(value).Icon(color);
				RenderHousing(value as BuildingTypeHousing, skins, color);

				nameLabel.SetText(new StructuredText($"{ITextElement.L(string.Format("building.{0}.name", value.name))}"));

				ITextElement.Localized cost = ITextElement.L("building.tooltip.cost", new StructuredText($"{value.cost}").ToTextElement);
				ITextElement.Localized health = ITextElement.L("building.tooltip.health", new StructuredText($"{value.health}").ToTextElement);
				ITextElement.Localized pillage = ITextElement.L("building.rules.pillage-reward", new StructuredText($"{value.pillageReward}").ToTextElement);
				ITextElement.Localized lore = ITextElement.L(string.Format("building.{0}.lore", value.name));
				commonInformationLabel.SetText(new StructuredText(
					$"{cost}\n{health}\n{pillage}\n<i>{LORE_COLOR}{lore}{ITextElement.IStyle.IColor.End.INSTANCE}</i>\n"));

				effectsLabel.SetText(BuildEffects(value));
			}
		}

		protected void Awake()
		{
			rules = GetComponentInParent<Rules>();
			diceToolTip = diceIcon.GetComponent<HasToolTip>();
		}

		protected void OnEnable()
		{
			Build();
			rules.OnSkinsChange += Build;
		}

		protected void OnDisable()
		{
			rules.OnSkinsChange -= Build;
		}

		private void Build()
		{
			BuildingType = buildingTypes.Get(buildingName);
		}

		// Housing shows its dice (tooltip: one line per face) and the inhabitant it hosts; other buildings hide both.
		private void RenderHousing(BuildingTypeHousing housing, PlayerSkins skins, PlayerColor color)
		{
			bool isHousing = housing != null;
			diceIcon.gameObject.SetActive(isHousing);
			inhabitantIcon.gameObject.SetActive(isHousing);
			if (!isHousing)
				return;

			diceIcon.sprite = housing.dicePrefab.icon;
			if (diceToolTip != null)
			{
				StructuredText.Builder faces = new StructuredText.Builder();
				faces.Add($"{ITextElement.L("building.tooltip.provide-dice")}\n");
				ResourceAmount[] yields = housing.possibleYields;
				for (int i = 0; i < yields.Length; i++)
					faces.Add($"• {yields[i]}\n");
				diceToolTip.text = faces.Build();
			}
			inhabitantIcon.sprite = skins.GetUnitVisualPrefab(housing.unitType).Icon(color);
		}

		private static StructuredText BuildEffects(BuildingType type)
		{
			StructuredText.Builder builder = new StructuredText.Builder();
			bool isHousing = type is BuildingTypeHousing;

			if (type.storageCapacity != ResourceAmount.ZERO)
			{
				// Gold, hammer, culture and disaster capacities are left out (the original zeroes them).
				ResourceAmount stores = type.storageCapacity;
				stores.gold = 0;
				stores.hammer = 0;
				stores.culture = 0;
				stores.disaster = 0;
				builder.Add($"{ITextElement.L("building.tooltip.stores", new StructuredText($"\n{stores}").ToTextElement)}\n");
			}
			if (type is BuildingTypeProducerFixed producer)
				builder.Add($"{ITextElement.L("building.tooltip.yields", new StructuredText($"{producer.yield}").ToTextElement)}\n");
			if (type.hasEffectDescription && !isHousing)
				builder.Add($"{ITextElement.L(string.Format("building.{0}.effect", type.name))}\n");

			DiceKingdoms.Game.BuildingType.Tower? tower = type.tower;
			if (tower.HasValue && !isHousing)
			{
				DiceKingdoms.Game.BuildingType.Tower value = tower.Value;
				builder.Add($"{ITextElement.L("building.rules.range", new StructuredText($"\n{value.range / 2} tiles").ToTextElement)}\n");
				string speed = (1f / (value.period * 0.1f)).ToString("F1");
				builder.Add($"{ITextElement.L("building.rules.attack-speed", new StructuredText($"\n{speed}/s").ToTextElement)}\n");
			}
			return builder.Build();
		}
	}
}
