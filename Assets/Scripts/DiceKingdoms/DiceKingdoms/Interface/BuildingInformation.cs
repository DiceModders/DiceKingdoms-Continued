using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// Panel of the selected building: name, icon, health/status, owner and description, effects, and the specialized
	// panel of its type. The build bar holders are hidden while a building is selected.
	public class BuildingInformation : MonoBehaviour
	{
		private static readonly Color LORE_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		[Header("Elements")]
		[SerializeField]
		private RectTransform elements;

		[SerializeField]
		private new Label name;

		[SerializeField]
		private Image icon;

		[SerializeField]
		private Label status;

		[SerializeField]
		private Label description;

		[SerializeField]
		private Label effects;

		[SerializeField]
		private RectTransform specializedPanelsHolder;

		[SerializeField]
		private RectTransform[] buildingButtonsHolders;

		[Header("Game References")]
		[SerializeField]
		private BuildingSelector buildingSelector;

		private BuildingSelector.BuildingOnIsland? selection;

		private readonly Dictionary<BuildingType, SpecializedPanel> specializedPanels = new Dictionary<BuildingType, SpecializedPanel>();

		private SpecializedPanel activeSpecializedPanel;

		private StatefulText<BuildingType> nameStateful;

		private StatefulText<Building> statusStateful;

		private StatefulText<(Player owner, BuildingType buildingType)> descriptionStateful;

		private StatefulText<BuildingType> effectsStateful;

		// Rebuild: what was last shown, so panels, icon and holders are only touched when it changes (the original
		// re-assigned them, and re-selected the specialized panel, every frame).
		private BuildingSelector.BuildingOnIsland? shownSelection;

		private Building? shownBuilding;

		private bool? holdersShown;

		private bool initialized;

		public void AddSpecializedPanel(BuildingType buildingType, SpecializedPanel panel)
		{
			specializedPanels[buildingType] = panel;
			RectTransform rect = panel.RectTransform;
			rect.SetParent(specializedPanelsHolder, false);
			rect.anchorMin = Vector2.zero;
			rect.anchorMax = Vector2.one;
			rect.sizeDelta = Vector2.zero;
			panel.gameObject.SetActive(false);
		}

		private void UpdateElements()
		{
			Building? building = null;
			if (selection.HasValue)
			{
				building = selection.GetValueOrDefault().island.grid.GetBuilding(selection.GetValueOrDefault().buildingId);
			}
			bool selectionChanged = !initialized || !Same(selection, shownSelection);
			bool buildingChanged = selectionChanged || building.HasValue != shownBuilding.HasValue
				|| building.HasValue && building.GetValueOrDefault() != shownBuilding.GetValueOrDefault();
			initialized = true;
			if (buildingChanged)
			{
				shownSelection = selection;
				shownBuilding = building;
				if (!building.HasValue)
				{
					elements.gameObject.SetActive(false);
				}
				else
				{
					BuildingSelector.BuildingOnIsland selected = selection.GetValueOrDefault();
					Building value = building.GetValueOrDefault();
					elements.gameObject.SetActive(true);
					nameStateful.State = value.type;
					statusStateful.State = value;
					descriptionStateful.State = (selected.island.Owner, value.type);
					effectsStateful.State = value.type;
					BuildingVisual visual = selected.island.grid.GetBuildingVisual(selected.buildingId);
					icon.sprite = visual != null ? visual.Icon(selected.island.Owner.Color) : null;
					if (specializedPanels.TryGetValue(value.type, out SpecializedPanel panel))
					{
						if (selectionChanged || panel != activeSpecializedPanel)
						{
							panel.Selection = selection;
						}
						if (panel != activeSpecializedPanel)
						{
							if (activeSpecializedPanel != null)
							{
								activeSpecializedPanel.Selection = null;
								activeSpecializedPanel.gameObject.SetActive(false);
							}
							panel.gameObject.SetActive(true);
							activeSpecializedPanel = panel;
						}
					}
					else if (activeSpecializedPanel != null)
					{
						// Forget the hidden panel, so selecting its building type again shows it again.
						activeSpecializedPanel.gameObject.SetActive(false);
						activeSpecializedPanel = null;
					}
				}
			}
			bool showHolders = !selection.HasValue;
			if (holdersShown != showHolders)
			{
				holdersShown = showHolders;
				for (int i = 0; i < buildingButtonsHolders.Length; i++)
				{
					buildingButtonsHolders[i].gameObject.SetActive(showHolders);
				}
			}
		}

		private static bool Same(BuildingSelector.BuildingOnIsland? a, BuildingSelector.BuildingOnIsland? b)
		{
			return a.HasValue == b.HasValue && (!a.HasValue || a.GetValueOrDefault().Equals(b.GetValueOrDefault()));
		}

		protected void Awake()
		{
			nameStateful = new StatefulText<BuildingType>(null, RenderName);
			nameStateful.Bind(name);
			statusStateful = new StatefulText<Building>(default, RenderStatus);
			statusStateful.Bind(status);
			descriptionStateful = new StatefulText<(Player owner, BuildingType buildingType)>(default, RenderDescription);
			descriptionStateful.Bind(description);
			effectsStateful = new StatefulText<BuildingType>(null, RenderEffects);
			effectsStateful.Bind(effects);
			UpdateElements();
		}

		protected void Update()
		{
			selection = buildingSelector.isActiveAndEnabled ? buildingSelector.SelectedBuilding : null;
			UpdateElements();
		}

		private static StructuredText RenderName(BuildingType buildingType)
		{
			if (buildingType == null)
			{
				return StructuredText.EMPTY;
			}
			return new StructuredText($"{ITextElement.L(string.Format("building.{0}.name", buildingType.name))}");
		}

		// "health / max", functional or disabled, then the disaster icon (disabled) or the dice (housing).
		private static StructuredText RenderStatus(Building building)
		{
			if (building.type == null)
			{
				return StructuredText.EMPTY;
			}
			StructuredText text = StructuredText.EMPTY
				+ $"{ITextElement.L("building.tooltip.health", ITextElement.T($"{building.health} / {building.type.health}"))}\n";
			if (building.Active)
			{
				text += $"{ITextElement.L("building.description.functional")}\n";
			}
			else
			{
				text += $"{ITextElement.L("building.description.disabled")}\n";
			}
			if (building.affectedByDisaster != null)
			{
				text += $"<size=300%>{building.affectedByDisaster}<size=100%>\n";
			}
			else if (building.type is BuildingTypeHousing housing)
			{
				text += $"\n<size=250%>{housing}<size=100%>\n";
			}
			return text;
		}

		private static StructuredText RenderDescription((Player owner, BuildingType buildingType) state)
		{
			BuildingType buildingType = state.buildingType;
			if (buildingType == null)
			{
				return StructuredText.EMPTY;
			}
			StructuredText text = StructuredText.EMPTY + $"<size=130%>{state.owner}<size=100%>\n";
			if (buildingType.pillageReward != ResourceAmount.ZERO)
			{
				text += $"{ITextElement.L("building.description.attacker-gain", ITextElement.T($"{buildingType.pillageReward}"))}\n";
			}
			if (buildingType.hasEffectDescription)
			{
				text += $"{ITextElement.L(string.Format("building.{0}.effect", buildingType.name))}\n";
			}
			text += $"<i>{LORE_COLOR}{ITextElement.L(string.Format("building.{0}.lore", buildingType.name))}{ITextElement.IStyle.IColor.End.INSTANCE}</i>\n";
			return text;
		}

		private static StructuredText RenderEffects(BuildingType buildingType)
		{
			if (buildingType == null)
			{
				return StructuredText.EMPTY;
			}
			StructuredText text = StructuredText.EMPTY;
			if (buildingType.storageCapacity != ResourceAmount.ZERO)
			{
				text += $"{ITextElement.L("building.tooltip.stores", ITextElement.T($"{buildingType.storageCapacity}"))}\n";
			}
			if (buildingType is BuildingTypeHousing housing)
			{
				text += $"{ITextElement.L("building.tooltip.provide-dice")}\n";
				for (int i = 0; i < housing.possibleYields.Length; i++)
				{
					text += $"• {housing.possibleYields[i]}\n";
				}
			}
			if (buildingType is BuildingTypeProducerFixed producer)
			{
				text += $"{ITextElement.L("building.tooltip.yields", ITextElement.T($"{producer.yield}"))}\n";
			}
			return text;
		}
	}
}
