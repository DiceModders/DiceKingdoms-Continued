using System;
using DiceKingdoms.Game;
using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// Build phase HUD: build bar (one button per buildable type, by tier), clean-tile / research / repair / burn tools,
	// market and university panels in the building information, single and bulk placers.
	public class BuildInterface : PhaseInterface<BuildData, BuildIslandState>
	{
		private static readonly Color LORE_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		[SerializeField]
		[Header("References")]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Disasters disasters;

		[SerializeField]
		private BuildingPlacer buildingPlacer;

		[SerializeField]
		private BuildingBulkPlacer buildingBulkPlacer;

		[SerializeField]
		private CleanTileTool cleanTileTool;

		[SerializeField]
		private AvailableActions availableActions;

		[SerializeField]
		private RectTransform[] buildingButtonsHolders;

		[SerializeField]
		private BuildingButton buildingButtonPrefab;

		[SerializeField]
		private RectTransform toolButtons;

		[SerializeField]
		private RectTransform buildingToolButtons;

		[SerializeField]
		private ButtonIcon cleanTileButton;

		[SerializeField]
		private Sprite cleanTileIcon;

		[SerializeField]
		private Sprite doubleCleanTileIcon;

		[SerializeField]
		private BaseButton researchButton;

		[SerializeField]
		private BaseButton repairBuildingButton;

		[SerializeField]
		private BaseButton burnBuildingButton;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private DisasterGauge disasterGauge;

		[SerializeField]
		private MarketInterface marketInterface;

		[SerializeField]
		private UniversityInterface universityInterface;

		[SerializeField]
		private BuildingInformation buildingInformation;

		[SerializeField]
		private BuildingSelector buildingSelector;

		[SerializeField]
		private ConfirmModal confirmModal;

		[SerializeField]
		private TechnologyInterface technologyInterface;

		[SerializeField]
		[Header("Inputs")]
		private InputActionReference cancelAction;

		[SerializeField]
		private InputActionReference keepPlacingAction;

		private Color colorMissing;

		private BuildingType[] buildableBuildingTypes;

		private BuildingButton[] buildingButtons;

		private ResourceAmount lastRefreshButtonStoredResources;

		private int lastRefreshButtonTechnologyCount;

		private AvailableActions.Action cancelAvailable;

		private AvailableActions.Action keepPlacingAvailable;

		// Rebuild: cached delegates; storage changes mark the buttons dirty (the original compared the storage every
		// frame); the tool button state is written only when it changes.
		private Action<InputAction.CallbackContext> inputCancel;

		private Action storageChangedHandler;

		private Statistics subscribedStatistics;

		private GameState subscribedGameState;

		private Action enterPhaseHandler;

		private bool buttonsDirty = true;

		private HasToolTip[] buildingButtonToolTips;

		private HasToolTip cleanTileToolTip;

		private HasToolTip researchToolTip;

		private HasToolTip repairToolTip;

		private HasToolTip burnToolTip;

		private bool? toolButtonsShown;

		public override bool AllowSkip => true;

		protected void Awake()
		{
			BuildingTypes types = buildingTypes;
			buildableBuildingTypes = new BuildingType[]
			{
				types.wall, types.farm, types.cottage, types.house, types.church, types.barracks, types.dock, types.university,
				types.storage, types.fishingShip, types.lighthouse, types.lumberCamp, types.stoneQuarry, types.guardTower,
				types.hospital, types.market, types.cathedral, types.windmill, types.sorcererTower, types.archeryRange,
				types.landCamp, types.wonder
			};
			colorMissing = colorPalette.LossColor;
			cancelAvailable = cancelAction.AvailableAction("cancel");
			keepPlacingAvailable = keepPlacingAction.AvailableAction("keep-placing");
			cleanTileButton.onClick += SelectCleanTileTool;
			researchButton.onClick += ToggleResearch;
			repairBuildingButton.onClick += RepairSelected;
			burnBuildingButton.onClick += BurnSelected;
			cleanTileToolTip = cleanTileButton.GetComponent<HasToolTip>();
			researchToolTip = researchButton.GetComponent<HasToolTip>();
			repairToolTip = repairBuildingButton.GetComponent<HasToolTip>();
			burnToolTip = burnBuildingButton.GetComponent<HasToolTip>();
			inputCancel = InputCancel;
			storageChangedHandler = MarkButtonsDirty;
			enterPhaseHandler = RefreshBuildingButtons;
			subscribedGameState = FindObjectOfType<GameState>();
			if (subscribedGameState != null)
			{
				subscribedGameState.onEnterPhase += enterPhaseHandler;
			}
		}

		protected void OnDestroy()
		{
			if (subscribedGameState != null)
			{
				subscribedGameState.onEnterPhase -= enterPhaseHandler;
			}
			if (subscribedStatistics != null)
			{
				subscribedStatistics.onStorageChanged -= storageChangedHandler;
			}
		}

		public override void OnDataInit()
		{
			base.OnDataInit();
			InitBuildingButtons();
			Data.onCleanTile += CleanTileCallback;
			if (subscribedStatistics != null)
			{
				subscribedStatistics.onStorageChanged -= storageChangedHandler;
			}
			subscribedStatistics = Data.Island.statistics;
			subscribedStatistics.onStorageChanged += storageChangedHandler;
			buttonsDirty = true;
		}

		private void MarkButtonsDirty()
		{
			buttonsDirty = true;
		}

		// One button per buildable type under the holder of its tier; click: bulk types go to the bulk placer, others to
		// the single placer (Shift keeps placing), both with the upgraded type.
		private void InitBuildingButtons()
		{
			// Built-in mods: the Casino button while its rule is on (Casino 1.0.2 CasinoType.ButtonsPrefix: appended / removed).
			buildableBuildingTypes = DiceKingdoms.Mods.CasinoFeature.BuildBar(buildableBuildingTypes);
			for (int h = 0; h < buildingButtonsHolders.Length; h++)
			{
				RectTransform holder = buildingButtonsHolders[h];
				for (int c = 0; c < holder.childCount; c++)
				{
					Destroy(holder.GetChild(c).gameObject);
				}
			}
			buildingButtons = new BuildingButton[buildableBuildingTypes.Length];
			buildingButtonToolTips = new HasToolTip[buildableBuildingTypes.Length];
			Player local = Player.LocalPlayer;
			for (int i = 0; i < buildableBuildingTypes.Length; i++)
			{
				BuildingType buildingType = buildableBuildingTypes[i];
				BuildingButton button = Instantiate(buildingButtonPrefab, buildingButtonsHolders[buildingType.tier - 1]);
				buildingButtons[i] = button;
				button.Button.Interactable = false;
				HasToolTip toolTip = button.GetComponent<HasToolTip>();
				buildingButtonToolTips[i] = toolTip;
				toolTip.text = new StructuredText($"");
				button.Button.Icon = local.Skins.GetBuildingVisualPrefab(buildingType).Icon(local.Color);
				button.Button.onClick += () => SelectBuildingType(buildingType);
			}
			marketInterface.Init(this);
			universityInterface.Init(this);
			buildingInformation.AddSpecializedPanel(buildingTypes.market, marketInterface);
			buildingInformation.AddSpecializedPanel(buildingTypes.university, universityInterface);
			// Built-in mods: the Casino's (empty) panel tells when a Casino is selected (Casino 1.0.2 CasinoPanel.ButtonsPostfix).
			DiceKingdoms.Mods.CasinoFeature.AddSelectionPanel(this, buildingInformation);
		}

		private void SelectBuildingType(BuildingType buildingType)
		{
			if (buildingType.bulkSize == 1)
			{
				buildingPlacer.SetCurrentBuildingType(Data.UpgradedBuildingType(buildingType));
				buildingBulkPlacer.SetCurrentBuildingType(null);
				availableActions.Available(keepPlacingAvailable);
			}
			else
			{
				buildingPlacer.SetCurrentBuildingType(null);
				buildingBulkPlacer.SetCurrentBuildingType(Data.UpgradedBuildingType(buildingType));
			}
			cleanTileTool.gameObject.SetActive(false);
			buildingSelector.gameObject.SetActive(false);
			availableActions.Available(cancelAvailable);
		}

		protected void OnEnable()
		{
			buildingPlacer.gameObject.SetActive(true);
			buildingBulkPlacer.gameObject.SetActive(true);
			toolButtons.gameObject.SetActive(true);
			cancelAction.action.performed += inputCancel;
			// Built-in mods (Upkeep / Casino windows: the mods' BuildInterface.OnEnable postfix).
			Shown = this;
			DiceKingdoms.Mods.ModEvents.Raise(ShownChanged, "BuildInterface.ShownChanged");
		}

		protected void OnDisable()
		{
			cancelAction.action.performed -= inputCancel;
			if (Shown == this)
			{
				Shown = null;
			}
			DiceKingdoms.Mods.ModEvents.Raise(ShownChanged, "BuildInterface.ShownChanged");
		}

		/// <summary>Built-in mods: the build interface while the build phase is shown (it holds the local island's BuildData), else null.</summary>
		public static BuildInterface Shown { get; private set; }

		/// <summary>Built-in mods: <see cref="Shown"/> changed (the mods' OnEnable / OnDisable postfixes).</summary>
		public static event System.Action ShownChanged;

		/// <summary>Built-in mods: the Casino's wheel button replaces the research button while a Casino is selected (Casino 1.0.2 CasinoPanel).</summary>
		public void SetResearchButtonLook(Sprite icon, StructuredText tooltip)
		{
			if (researchButton is ButtonIcon button && icon != null)
			{
				if (savedResearchIcon == null)
				{
					savedResearchIcon = button.Icon;
				}
				button.Icon = icon;
			}
			if (researchToolTip != null && tooltip != null)
			{
				researchToolTip.text = tooltip;
			}
		}

		/// <summary>Built-in mods: the research button's own look again (the Casino was deselected).</summary>
		public void RestoreResearchButtonLook()
		{
			if (researchButton is ButtonIcon button && savedResearchIcon != null)
			{
				button.Icon = savedResearchIcon;
			}
			savedResearchIcon = null;
			if (researchToolTip != null)
			{
				researchToolTip.text = ToolTipTextResearch();
			}
		}

		private Sprite savedResearchIcon;

		public override void Enter()
		{
			base.Enter();
			buildingPlacer.SetCurrentBuildingType(null);
			buildingBulkPlacer.SetCurrentBuildingType(null);
			cleanTileTool.gameObject.SetActive(false);
			RefreshButtons();
		}

		public override void Sync()
		{
			buildingPlacer.SetCurrentBuildingType(null);
			buildingBulkPlacer.SetCurrentBuildingType(null);
			buildingPlacer.gameObject.SetActive(false);
			buildingBulkPlacer.gameObject.SetActive(false);
			cleanTileTool.gameObject.SetActive(false);
			toolButtons.gameObject.SetActive(false);
			SetToolButtonsShown(false);
			buildingSelector.gameObject.SetActive(true);
			availableActions.Unavailable(cancelAvailable);
			availableActions.Unavailable(keepPlacingAvailable);
			RefreshButtons();
		}

		// Bulk affordability for the placer; buttons refreshed when the storage or the learnt technologies changed;
		// repair/burn shown while a building is selected (ACTIVE) and usable on the own island with an affordable tool.
		protected void Update()
		{
			BuildData data = Data;
			if (data == null)
			{
				return;
			}
			if (buildingBulkPlacer.CurrentBuildingType != null)
			{
				// Built-in mods: the wall placer shows red when the pieces would go over the building limit.
				buildingBulkPlacer.canAfford = data.CanAffordBulk(buildingBulkPlacer.CurrentBuildingType, buildingBulkPlacer.CurrentBulkSize)
					&& DiceKingdoms.Mods.ModBuildingLimits.FitsBulk(data.Island, buildingBulkPlacer.CurrentBuildingType, buildingBulkPlacer.CurrentBulkSize);
			}
			if (buttonsDirty || data.Island.statistics.LearntTechnologies.Count != lastRefreshButtonTechnologyCount)
			{
				RefreshButtons();
			}
			bool shown = false;
			bool usable = false;
			if (TurnPhase.State == PhaseState.ACTIVE)
			{
				BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
				shown = selected.HasValue;
				usable = shown && data.CanAffordTool && data.ToolsUnlocked && selected.GetValueOrDefault().island == data.Island;
			}
			SetToolButtonsShown(shown);
			repairBuildingButton.Interactable = usable;
			burnBuildingButton.Interactable = usable;
		}

		private void SetToolButtonsShown(bool shown)
		{
			if (toolButtonsShown != shown)
			{
				toolButtonsShown = shown;
				buildingToolButtons.gameObject.SetActive(shown);
			}
		}

		private StructuredText TooltipText(BuildingType buildingType)
		{
			Player local = Player.LocalPlayer;
			StructuredText text = StructuredText.EMPTY + $"<size=130%>{(buildingType, local)} {ITextElement.L(string.Format("building.{0}.name", buildingType.name))}";
			if (buildingType is BuildingTypeHousing)
			{
				text += $" {buildingType}";
			}
			text += $"<size=100%>\n{ITextElement.L("building.tooltip.cost", ITextElement.T($"{buildingType.cost}"))}\n";
			if (!Data.CanAfford(buildingType))
			{
				ResourceAmount missing = ResourceAmount.Max(buildingType.cost - Data.Island.statistics.Storage.stored, ResourceAmount.ZERO);
				text += $"{colorMissing}{ITextElement.L("building.tooltip.missing", ITextElement.T($"{missing}"))}{ITextElement.IStyle.IColor.End.INSTANCE}\n";
			}
			if (!Data.Unlocked(buildingType))
			{
				text += $"{colorMissing}{ITextElement.L("building.tooltip.not-researched")}{ITextElement.IStyle.IColor.End.INSTANCE}\n";
			}
			if (Data.DemoLocked(buildingType))
			{
				text += $"{colorMissing}{ITextElement.L("building.tooltip.not-in-demo")}{ITextElement.IStyle.IColor.End.INSTANCE}\n";
			}
			if (buildingType.hasEffectDescription)
			{
				text += $"{ITextElement.L(string.Format("building.{0}.effect", buildingType.name))}\n";
			}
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
			if (buildingType is BuildingTypeTech)
			{
				text += $"{ITextElement.L("building.tooltip.unlocks-research")}\n";
			}
			text += $"{ITextElement.L("building.tooltip.health", ITextElement.T($"{buildingType.health}"))}\n";
			text += $"<size=80%><i>{LORE_COLOR}{ITextElement.L(string.Format("building.{0}.lore", buildingType.name))}{ITextElement.IStyle.IColor.End.INSTANCE}</i><size=100%>\n";
			// Built-in mods: "On this island: n of m" (ModCore's TooltipText postfix).
			string limit = DiceKingdoms.Mods.ModBuildingLimits.TooltipLine(Data.Island, buildingType);
			if (limit != null)
			{
				text += new StructuredText(new ITextElement[] { new ITextElement.Raw { value = "\n" + limit } });
			}
			return text;
		}

		private StructuredText ToolTipTextCleanTileTool()
		{
			return new StructuredText($"{ITextElement.L("buildings.tool.clean-tile", ITextElement.T($"{Data.toolCost}"))}");
		}

		private StructuredText ToolTipTextResearch()
		{
			return new StructuredText($"{ITextElement.L("buildings.tool.research")}");
		}

		private StructuredText ToolTipTextRepairBuildingTool()
		{
			return new StructuredText($"{ITextElement.L("buildings.tool.repair-building", ITextElement.T($"{Data.toolCost}"), new ITextElement.Integer { value = Data.repairToolAmount })}");
		}

		private StructuredText ToolTipTextBurnBuildingTool()
		{
			return new StructuredText($"{ITextElement.L("buildings.tool.burn-building", ITextElement.T($"{Data.toolCost}"))}");
		}

		// Per button: upgraded type, interactable = affordable, unlocked, not demo-locked and ACTIVE; icon in the local
		// player's skin; padlocks; tooltip. Then the market buttons.
		private void RefreshBuildingButtons()
		{
			BuildData data = Data;
			if (data == null || buildingButtons == null)
			{
				return;
			}
			Player local = Player.LocalPlayer;
			bool active = data.turnPhase.State == PhaseState.ACTIVE;
			for (int i = 0; i < buildableBuildingTypes.Length; i++)
			{
				BuildingType buildingType = data.UpgradedBuildingType(buildableBuildingTypes[i]);
				BuildingButton button = buildingButtons[i];
				bool demoLocked = data.DemoLocked(buildingType);
				bool unlocked = data.Unlocked(buildingType);
				// Built-in mods: a building at its limit on this island is greyed out (ModCore's RefreshBuildingButtons postfix).
				button.Button.Interactable = data.CanAfford(buildingType) && unlocked && !demoLocked && active
					&& !DiceKingdoms.Mods.ModBuildingLimits.AtLimit(data.Island, buildableBuildingTypes[i]);
				button.Button.Icon = local.Skins.GetBuildingVisualPrefab(buildingType).Icon(local.Color);
				button.DemoLocked = demoLocked;
				button.ResearchLocked = !demoLocked && !unlocked;
				buildingButtonToolTips[i].text = TooltipText(buildingType);
			}
			marketInterface.RefreshButtons();
		}

		public void RefreshButtons()
		{
			BuildData data = Data;
			if (data == null)
			{
				return;
			}
			Statistics statistics = data.Island.statistics;
			buttonsDirty = false;
			lastRefreshButtonStoredResources = statistics.Storage.stored;
			lastRefreshButtonTechnologyCount = statistics.LearntTechnologies.Count;
			RefreshBuildingButtons();
			bool active = data.turnPhase.State == PhaseState.ACTIVE;
			cleanTileButton.Interactable = data.CanAffordTool && data.ToolsUnlocked && active;
			cleanTileButton.Icon = BuildData.HasDoubleCleanTile(statistics) ? doubleCleanTileIcon : cleanTileIcon;
			researchButton.Interactable = active;
			cleanTileToolTip.text = ToolTipTextCleanTileTool();
			researchToolTip.text = DiceKingdoms.Mods.CasinoFeature.WheelButtonActive ? DiceKingdoms.Mods.CasinoFeature.WheelTooltip : ToolTipTextResearch();
			repairToolTip.text = ToolTipTextRepairBuildingTool();
			burnToolTip.text = ToolTipTextBurnBuildingTool();
		}

		private void CleanTileCallback(int2 position, NatureTile? natureTile, ResourceAmount yield)
		{
			cleanTileTool.PlayCleanVisual(Data.Island, position, natureTile, yield);
		}

		// Asks first when the clean would make a meteorite strike (the disaster points would reach its threshold).
		[UsedImplicitly]
		public void OnUse(int2 position)
		{
			CleanTileTool.YieldAmount yield = cleanTileTool.Yield(Data.Island, position);
			int stored = Data.Island.statistics.Storage.stored.disaster;
			int threshold = disasters.meteorite.threshold;
			if (stored < threshold && stored + yield.resources.disaster + yield.random >= threshold)
			{
				confirmModal.OpenConfirm(new StructuredText($"{Resource.DISASTER}"),
					new StructuredText($"{ITextElement.L("information.too-much-clean")}"), null, () => Data.CleanTile(position), null);
			}
			else
			{
				Data.CleanTile(position);
			}
			RefreshButtons();
			if (!cleanTileButton.Interactable)
			{
				cleanTileTool.gameObject.SetActive(false);
				availableActions.Unavailable(cancelAvailable);
			}
		}

		// Shift (keep placing) keeps the type selected while it stays affordable.
		[UsedImplicitly]
		public void OnPlace(Building building)
		{
			Data.PlaceBuilding(building);
			// Built-in mods: keep placing stops at the building limit (ModCore's CanAfford postfix outside the build bar).
			if (!keepPlacingAction.action.IsPressed() || !Data.CanAfford(building.type)
				|| DiceKingdoms.Mods.ModBuildingLimits.AtLimit(Data.Island, building.type))
			{
				buildingPlacer.SetCurrentBuildingType(null);
				availableActions.Unavailable(cancelAvailable);
				availableActions.Unavailable(keepPlacingAvailable);
				buildingSelector.gameObject.SetActive(true);
			}
			RefreshButtons();
		}

		[UsedImplicitly]
		public void OnPlaceBulk(Building[] buildings)
		{
			Data.PlaceBuildingBulk(buildings);
			buildingBulkPlacer.SetCurrentBuildingType(null);
			availableActions.Unavailable(cancelAvailable);
			buildingSelector.gameObject.SetActive(true);
			RefreshButtons();
		}

		private void InputCancel(InputAction.CallbackContext context)
		{
			buildingPlacer.SetCurrentBuildingType(null);
			buildingBulkPlacer.SetCurrentBuildingType(null);
			cleanTileTool.gameObject.SetActive(false);
			buildingSelector.gameObject.SetActive(true);
			availableActions.Unavailable(cancelAvailable);
			availableActions.Unavailable(keepPlacingAvailable);
		}

		public BuildingButton GetBuildingButton(BuildingType type)
		{
			for (int i = 0; i < buildableBuildingTypes.Length; i++)
			{
				if (buildableBuildingTypes[i] == type)
				{
					return buildingButtons[i];
				}
			}
			return null;
		}

		private void SelectCleanTileTool()
		{
			buildingPlacer.SetCurrentBuildingType(null);
			buildingBulkPlacer.SetCurrentBuildingType(null);
			cleanTileTool.gameObject.SetActive(true);
			availableActions.Available(cancelAvailable);
		}

		private void ToggleResearch()
		{
			// Built-in mods: while a Casino is selected this button is the wheel button (Casino 1.0.2 CasinoPanel).
			if (DiceKingdoms.Mods.CasinoFeature.WheelButtonActive)
			{
				DiceKingdoms.Mods.CasinoFeature.OpenWheel();
				return;
			}
			technologyInterface.Island = Data.Island;
			technologyInterface.Toggle();
		}

		private void RepairSelected()
		{
			BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
			if (!selected.HasValue || selected.GetValueOrDefault().island != Data.Island)
			{
				return;
			}
			Data.RepairBuilding(selected.GetValueOrDefault().buildingId);
			RefreshButtons();
		}

		private void BurnSelected()
		{
			BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
			if (!selected.HasValue || selected.GetValueOrDefault().island != Data.Island)
			{
				return;
			}
			Data.BurnBuilding(selected.GetValueOrDefault().buildingId);
			RefreshButtons();
		}

		// ------------------------------------------------------------------ built-in Tweaks 1.0.1 build keys (BuildHotkeys.cs)

		/// <summary>The pickaxe key: exactly the pickaxe button's click (placers cleared, the clean-tile tool on).</summary>
		public void ModPickaxe()
		{
			SelectCleanTileTool();
		}

		/// <summary>
		/// The burn key: burns the local player's building under the mouse with the game's own burn action (as the burn button), then refreshes
		/// the buttons. Only the own island; the Castle only when <paramref name="allowCastle"/>. False when nothing was burnt.
		/// </summary>
		public bool ModBurnUnderMouse(bool allowCastle)
		{
			TilePointer pointer = buildingSelector != null ? buildingSelector.Pointer : null;
			if (Data == null || pointer == null || !pointer.selection.HasValue)
			{
				return false;
			}
			TilePointer.Selection selection = pointer.selection.Value;
			Island own = Data.Island;
			if (own == null || selection.island != own)
			{
				return false;
			}
			Building.Id? id = own.grid.BuildingAt(selection.position);
			if (!id.HasValue)
			{
				return false;
			}
			Building? building = own.grid.GetBuilding(id.Value);
			if (!allowCastle && building.HasValue && building.Value.type is BuildingTypeCastle)
			{
				DevLog.Info("[Mods] burn key: that is your Castle; skipped (burning the Castle with the key is off)");
				return false;
			}
			Data.BurnBuilding(id.Value);
			RefreshButtons();
			return true;
		}
	}
}
