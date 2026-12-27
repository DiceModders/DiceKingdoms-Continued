using System;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using Utility.UI;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Places one building of the current type: preview model at the pointed tile (R rotates, T mirrors), validity /
	// disease-risk colouring, confirmation for overpopulation or more disease risk, then onPlace(building).
	public class BuildingPlacer : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private TilePointer tilePointer;

		[SerializeField]
		private AvailableActions availableActions;

		[SerializeField]
		private CursorVariation buildCursor;

		[SerializeField]
		private ConfirmModal confirmModal;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Disasters disasters;

		[SerializeField]
		[Header("Sounds")]
		private Sound placeSound;

		[SerializeField]
		private Sound rotateSound;

		[Header("Events")]
		[SerializeField]
		private UnityEvent<Building> onPlace;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference rotateAction;

		[SerializeField]
		private InputActionReference mirrorAction;

		[SerializeField]
		private InputActionReference placeAction;

		private BuildingIndicator.Client[] buildingIndicators;

		private AudioSources audioSources;

		private BuildingVisual buildingPreview;

		private Building? currentBuilding;

		private BuildingType currentBuildingType;

		private bool valid;

		private bool riskDisease;

		private bool overpopulation;

		private AvailableActions.Action rotateAvailable;

		private AvailableActions.Action mirrorAvailable;

		private Interface @interface;

		private CursorHelper.Override? cursorOverride;

		// Rebuild: cached input callbacks, and the last building/island the preview model was applied for
		// (the original re-applied the preview every frame).
		private Action<InputAction.CallbackContext> inputRotate;

		private Action<InputAction.CallbackContext> inputMirror;

		private Action<InputAction.CallbackContext> inputPlace;

		private Building? previewBuilding;

		private Island previewIsland;

		private TilePointer.Style? tintedStyle;

		public BuildingType CurrentBuildingType => currentBuildingType;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			@interface = GetComponentInParent<Interface>();
			BuildingIndicator[] indicators = FindObjectsByType<BuildingIndicator>(FindObjectsSortMode.None);
			buildingIndicators = new BuildingIndicator.Client[indicators.Length];
			for (int i = 0; i < indicators.Length; i++)
			{
				buildingIndicators[i] = indicators[i].NewClient();
			}
			rotateAvailable = rotateAction.AvailableAction("rotate");
			mirrorAvailable = mirrorAction.AvailableAction("mirror");
			inputRotate = InputRotate;
			inputMirror = InputMirror;
			inputPlace = InputPlace;
		}

		protected void Update()
		{
			TilePointer.Selection? selection = tilePointer.selection;
			if (!selection.HasValue || currentBuildingType == null)
			{
				EndCursorOverride();
			}
			else if (!cursorOverride.HasValue)
			{
				cursorOverride = CursorHelper.StartOverride(buildCursor, 0f);
			}
			if (currentBuildingType == null)
			{
				currentBuilding = null;
				CancelIndicators();
				return;
			}
			if (!selection.HasValue)
			{
				currentBuilding = null;
				CancelIndicators();
				SetPreviewActive(false);
				return;
			}
			Island island = selection.Value.island;
			GridTransform gridTransform = tilePointer.GridTransform;
			Building building = new Building
			{
				type = currentBuildingType,
				transform = gridTransform,
				health = currentBuildingType.health
			};
			for (int i = 0; i < buildingIndicators.Length; i++)
			{
				buildingIndicators[i].SetSelected(island, currentBuildingType, gridTransform, true);
			}
			currentBuilding = building;
			if (previewIsland != island || !previewBuilding.HasValue || previewBuilding.Value != building)
			{
				previewIsland = island;
				previewBuilding = building;
				buildingPreview.Apply(building, island.grid, true);
				tintedStyle = null;
			}
			valid = @interface.Island == island && island.grid.CanPlaceBuilding(building);
			riskDisease = Disease.DoesRiskMoreDisease(building, island);
			int population = island.grid.Population;
			int foodCapacity = 0;
			foreach (Building existing in island.grid.Buildings)
			{
				foodCapacity += existing.type.storageCapacity.food;
			}
			overpopulation = foodCapacity + currentBuildingType.storageCapacity.food <= population
				&& currentBuildingType is BuildingTypeHousing;
			tilePointer.CurrentStyle = valid
				? (riskDisease ? TilePointer.Style.RISK_DISEASE : TilePointer.Style.VALID)
				: TilePointer.Style.INVALID;
			if (tintedStyle != tilePointer.CurrentStyle)
			{
				tintedStyle = tilePointer.CurrentStyle;
				buildingPreview.ColoredPaper.Tint(tilePointer.PreviewTint);
			}
			SetPreviewActive(true);
		}

		protected void OnEnable()
		{
			rotateAction.action.performed += inputRotate;
			placeAction.action.performed += inputPlace;
			mirrorAction.action.performed += inputMirror;
		}

		protected void OnDisable()
		{
			if (gameObject.scene.isLoaded)
			{
				tilePointer.Reset();
			}
			currentBuilding = null;
			CancelIndicators();
			availableActions.Unavailable(rotateAvailable);
			availableActions.Unavailable(mirrorAvailable);
			rotateAction.action.performed -= inputRotate;
			placeAction.action.performed -= inputPlace;
			mirrorAction.action.performed -= inputMirror;
			EndCursorOverride();
			confirmModal.Close();
		}

		public void SetCurrentBuildingType(BuildingType buildingType)
		{
			currentBuildingType = buildingType;
			if (buildingPreview != null)
			{
				Pool.Free(buildingPreview);
				buildingPreview = null;
			}
			previewBuilding = null;
			previewIsland = null;
			tintedStyle = null;
			if (buildingType == null)
			{
				tilePointer.Reset();
				availableActions.Unavailable(rotateAvailable);
				availableActions.Unavailable(mirrorAvailable);
				return;
			}
			Assert.AreEqual(buildingType.bulkSize, 1);
			buildingPreview = Pool.Allocate(Player.LocalPlayer.Skins.GetBuildingVisualPrefab(buildingType), transform);
			buildingPreview.SetHealth(1f, 0);
			buildingPreview.gameObject.SetActive(false);
			tilePointer.SetTiles(buildingType.localPositions);
			availableActions.Available(rotateAvailable);
			availableActions.Available(mirrorAvailable);
			// No smoke or fire particles on the preview model.
			ParticleSystem[] particles = buildingPreview.GetComponentsInChildren<ParticleSystem>();
			for (int i = 0; i < particles.Length; i++)
			{
				particles[i].gameObject.SetActive(false);
			}
		}

		private void InputRotate(InputAction.CallbackContext context)
		{
			Rotate();
		}

		private void InputMirror(InputAction.CallbackContext context)
		{
			Mirror();
		}

		private void InputPlace(InputAction.CallbackContext context)
		{
			Place();
		}

		private void Rotate()
		{
			if (!currentBuilding.HasValue)
			{
				return;
			}
			audioSources.Play(rotateSound, null);
			tilePointer.Orientation = tilePointer.Orientation.Increment;
		}

		private void Mirror()
		{
			if (!currentBuilding.HasValue)
			{
				return;
			}
			audioSources.Play(rotateSound, null);
			tilePointer.Mirroring = tilePointer.Mirroring.Opposite;
		}

		private void Place()
		{
			if (!currentBuilding.HasValue || !valid)
			{
				return;
			}
			Building building = currentBuilding.Value;
			if (overpopulation)
			{
				ConfirmThenPlace(building, new StructuredText($"{(ITextElement)ITextElement.OtherIcon.POPULATION}"),
					new StructuredText($"{(ITextElement)ITextElement.L("information.overpopulation")}"), "overpopulation");
			}
			else if (riskDisease)
			{
				ConfirmThenPlace(building, new StructuredText($"{disasters.disease}"),
					new StructuredText($"{(ITextElement)ITextElement.L("information.risk-disease")}"), "risk-disease");
			}
			else
			{
				DoPlace(building);
			}
		}

		private void DoPlace(Building building)
		{
			audioSources.Play(placeSound, null);
			previewBuilding = null;
			onPlace.Invoke(building);
			@interface.OnOnBuild(building.type);
		}

		private void ConfirmThenPlace(Building building, StructuredText icon, StructuredText warning, string dontShowAgainId)
		{
			confirmModal.OpenConfirm(icon, warning, null, () => DoPlace(building), dontShowAgainId);
		}

		private void CancelIndicators()
		{
			for (int i = 0; i < buildingIndicators.Length; i++)
			{
				buildingIndicators[i].Cancel();
			}
		}

		private void EndCursorOverride()
		{
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.Value);
				cursorOverride = null;
			}
		}

		private void SetPreviewActive(bool active)
		{
			if (buildingPreview != null && buildingPreview.gameObject.activeSelf != active)
			{
				buildingPreview.gameObject.SetActive(active);
			}
		}
	}
}
