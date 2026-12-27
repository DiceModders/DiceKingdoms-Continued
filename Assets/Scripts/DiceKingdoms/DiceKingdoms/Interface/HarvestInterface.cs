using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Harvest screen (PRES, plus the WIRE re-roll request). One die per active housing building of the local island,
	// shown in a "keep" grid; clicking a die moves it to the "re-roll" grid; the re-roll button sends their ids (in
	// dictionary insertion order = building id order, as the original client) to the host. Rolled dice are thrown
	// to random spots of the re-roll grid, then re-ordered once all dice rest for idleReOrderThreshold.
	// Resource icons: skulls fly as soon as their die rests; enemy Rituals skulls after banner + 3.5 s; in SYNC the
	// producers' and the dice's other icons fly to the HUD counters, spread over the sync time; when all arrived the
	// client acknowledges the end of its harvest to the host (HarvestPhase.AcknowledgeEnd).
	// The icon queue is shuffled with GameState.random and each icon draws one NextFloat from it, as the original
	// (on a host this consumes the match random in a frame-rate dependent way, in the original too).
	public class HarvestInterface : PhaseInterface<HarvestData, HarvestIslandState>
	{
		[Serializable]
		public struct DiceGrid
		{
			public float2 canvasGridCenter;

			public float canvasGridSize;

			public float worldDiceSize;

			[HideInInspector]
			public float z;

			private float2 offset;

			private float2 cellSize;

			private int currentX;

			private int currentY;

			private int2 max;

			// Random point inside the grid (half a cell from its edges); UnityEngine.Random x then y.
			public float2 RandomWithin
			{
				get
				{
					float x = UnityEngine.Random.value;
					float y = UnityEngine.Random.value;
					return new float2(x * cellSize.x * (max.x - 1) + offset.x + cellSize.x * 0.5f, y * cellSize.y * (max.y - 1) + offset.y + cellSize.y * 0.5f);
				}
			}

			// diceGridSize x diceGridSize cells of worldDiceSize; z = distance from the camera at which the grid covers
			// canvasGridSize reference pixels.
			public void Setup(int diceGridSize, Canvas canvas)
			{
				CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
				float gridWorldSize = diceGridSize * worldDiceSize;
				float referenceHeight = scaler.referenceResolution.y;
				float tan = (float)math.tan((double)(canvas.worldCamera.fieldOfView * Mathf.Deg2Rad * 0.5f));
				max = new int2(diceGridSize, diceGridSize);
				currentX = 0;
				currentY = 0;
				z = referenceHeight / canvasGridSize * gridWorldSize / (tan + tan);
				cellSize = new float2(worldDiceSize, worldDiceSize);
				offset = canvasGridCenter * gridWorldSize / canvasGridSize - gridWorldSize * 0.5f;
			}

			// Row by row from the top left.
			public float2 NextPosition()
			{
				Assert.IsTrue(currentY < max.y, "currentY < max.y");
				float2 position = new float2(cellSize.x * (currentX + 0.5f) + offset.x, cellSize.y * (max.y - currentY - 0.5f) + offset.y);
				currentX++;
				if (max.x <= currentX)
				{
					currentY++;
					currentX = 0;
				}
				return position;
			}

			public void Reset()
			{
				currentX = 0;
				currentY = 0;
			}
		}

		private class BuildingDice
		{
			public enum State
			{
				KEEP = 0,
				RE_ROLL = 1,
				ROLL = 2
			}

			// Glide time between grid cells (seconds).
			private const float MOVE_DURATION = 0.4f;

			public Building.Id buildingId;

			public Dice dice;

			public State state;

			public Dice.Face faceUp;

			// Rebuild: last value given to the hover cursor.
			public bool? hooverEnabled;

			public void Move(ref DiceGrid diceGrid)
			{
				float2 position = diceGrid.NextPosition();
				dice.Move(new float3(position.x, 0f, position.y), math.inverse(faceUp.Rotation), MOVE_DURATION);
			}

			public void Roll(Dice.Face faceUp, float2 position)
			{
				state = State.ROLL;
				this.faceUp = faceUp;
				dice.Roll(new float3(position.x, 0f, position.y), faceUp);
			}

			public void Restore(ref DiceGrid diceGrid, Dice.Face faceUp)
			{
				this.faceUp = faceUp;
				float2 position = diceGrid.NextPosition();
				dice.Move(new float3(position.x, 0f, position.y), math.inverse(faceUp.Rotation), 0f);
			}
		}

		// Camera glide to the island when the dice appear (seconds).
		private const float FOCUS_DURATION = 0.5f;

		// Interval between two icon launches during the ACTIVE part (seconds).
		private const float RESOURCE_INTERVAL = 0.05f;

		// Rituals skulls fly this long after the banner (seconds).
		private const float RITUALS_DELAY = 3.5f;

		private const float GRID_Z_TOLERANCE = 0.001f;

		private static readonly Resource[] resources = (Resource[])Enum.GetValues(typeof(Resource));

		private static readonly Predicate<HarvestedResourceVisual> isCollected = h => h.Collected;

		private readonly Dictionary<Building.Id, BuildingDice> dices = new Dictionary<Building.Id, BuildingDice>();

		private readonly Dictionary<BuildingDice, ResourceAmount> diceYields = new Dictionary<BuildingDice, ResourceAmount>();

		private readonly List<BuildingDice> sortedDices = new List<BuildingDice>();

		private readonly List<float2> rollPositions = new List<float2>();

		private bool ordered;

		private float? idleSince;

		private readonly HashSet<BuildingDice> harvestedDices = new HashSet<BuildingDice>();

		private readonly HashSet<BuildingDice> harvestedSkulls = new HashSet<BuildingDice>();

		private bool harvestedRituals;

		private bool harvestedProducers;

		private float? resourceHarvestCooldown;

		private readonly List<DiceFaceYields.Icon> resourceHarvestQueue = new List<DiceFaceYields.Icon>();

		private readonly List<HarvestedResourceVisual> harvestedResources = new List<HarvestedResourceVisual>();

		private int collected;

		private bool doneResources;

		private ResourceAmount alreadyCollected;

		[SerializeField]
		[Header("References")]
		private ButtonLabel reRollButton;

		[SerializeField]
		private Transform dicesHolder;

		[SerializeField]
		private BuildingSelector defaultBuildingSelector;

		[SerializeField]
		private TilePointer tilePointer;

		[SerializeField]
		private ResourceStorageInterface[] resourceStorageInterfaces;

		[SerializeField]
		private EnoughFoodInterface enoughFoodInterface;

		[SerializeField]
		private DisasterGauge disasterGauge;

		[SerializeField]
		private RectTransform background;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Canvas canvas;

		[SerializeField]
		private HarvestedResourceVisual harvestedResourceVisualPrefab;

		[SerializeField]
		private Transform harvestedResourcesHolder;

		[SerializeField]
		private Transform producersBackground;

		[SerializeField]
		private HarvestProducerIcon farmProducerIcon;

		[SerializeField]
		private HarvestProducerIcon windmillProducerIcon;

		[SerializeField]
		private HarvestProducerIcon cathedralProducerIcon;

		[SerializeField]
		private HarvestProducerIcon lumberCampIcon;

		[SerializeField]
		private HarvestProducerIcon stoneQuarryIcon;

		[SerializeField]
		private HarvestProducerIcon fishingShipIcon;

		[SerializeField]
		private LogInterface logInterface;

		[SerializeField]
		private PlayerSummaries playerSummaries;

		[Header("Sounds")]
		[SerializeField]
		private Sound moveDiceSound;

		[SerializeField]
		private Sound skullDiceSound;

		[SerializeField]
		private Sound harvestResourceSound;

		[SerializeField]
		private Sound dicePopSound;

		[Header("Constants - Dice")]
		[SerializeField]
		private DiceGrid keepGrid;

		[SerializeField]
		private DiceGrid reRollGrid;

		[SerializeField]
		private int minGridSize;

		[SerializeField]
		private float idleReOrderThreshold;

		[SerializeField]
		private float avoidanceDistance;

		[SerializeField]
		private int maxAvoidanceAttempts;

		[SerializeField]
		[Header("Constants - Resources")]
		private float minimumResourceFlyTime;

		[SerializeField]
		private int collectCountMiddlePitch;

		[SerializeField]
		private float collectMinPitch;

		[SerializeField]
		private float collectMaxPitch;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference selectAction;

		private AudioSources audioSources;

		private readonly List<(HarvestProducerIcon icon, BuildingTypeProducer producer)> producers = new List<(HarvestProducerIcon, BuildingTypeProducer)>();

		// Rebuild: cached delegates, scratch lists and the last re-roll label shown.
		private Action<(Building.Id building, ResourceAmount result)[]> onRollResults;

		private Action<(Building.Id building, ResourceAmount result)[]> onRestore;

		private Action<InputAction.CallbackContext> onSelect;

		private Comparison<BuildingDice> compareDices;

		private readonly List<Building> producerBuildings = new List<Building>();

		private readonly List<Building.Id> reRollIds = new List<Building.Id>();

		private int2? shownReRolls;

		// As in the original: only WinInterface returns false.
		public override bool AllowSkip => true;

		// Rests: dice that finished rolling become KEEP; once all rest long enough they are re-ordered. Skull dice and
		// rolling dice have no hover cursor.
		private void UpdateDices()
		{
			if (!ordered)
			{
				bool allIdle = true;
				for (int i = 0; i < sortedDices.Count; i++)
				{
					BuildingDice dice = sortedDices[i];
					allIdle &= dice.dice.Idle;
					if (dice.state == BuildingDice.State.ROLL && dice.dice.Idle)
					{
						dice.state = BuildingDice.State.KEEP;
						UpdateSummary();
					}
				}
				if (!allIdle)
				{
					idleSince = null;
				}
				else if (!idleSince.HasValue)
				{
					idleSince = Time.time;
				}
				else if (idleReOrderThreshold <= Time.time - idleSince.GetValueOrDefault())
				{
					ReOrder();
				}
			}
			HarvestData data = Data;
			for (int i = 0; i < sortedDices.Count; i++)
			{
				BuildingDice dice = sortedDices[i];
				bool hoover = data.Yield(dice.buildingId).disaster == 0 && dice.state != BuildingDice.State.ROLL;
				if (dice.hooverEnabled != hoover)
				{
					dice.hooverEnabled = hoover;
					dice.dice.hooverCursor.enabled = hoover;
				}
			}
		}

		// First results of the phase: screen on, camera to the island, one die per active housing building.
		private void CreateDices()
		{
			UpdateSummary();
			UpdateProducerIcons();
			background.gameObject.SetActive(true);
			logInterface.RequestShorten(this);
			CameraMovement cameraMovement = FindFirstObjectByType<CameraMovement>();
			IslandGrid grid = Data.Island.grid;
			cameraMovement.focus = new CameraMovement.Focus(grid, FOCUS_DURATION, false);
			defaultBuildingSelector.gameObject.SetActive(false);
			tilePointer.gameObject.SetActive(false);
			reRollButton.gameObject.SetActive(TurnPhase.State == PhaseState.ACTIVE);
			foreach (Building building in grid.Buildings)
			{
				if (!(building.type is BuildingTypeHousing housing) || !building.Active)
				{
					continue;
				}
				BuildingDice dice = new BuildingDice
				{
					buildingId = building.id,
					dice = Pool.Allocate(housing.dicePrefab, dicesHolder),
					state = BuildingDice.State.KEEP,
					faceUp = Dice.Face.PY
				};
				dices[building.id] = dice;
				dice.dice.Reset();
				dice.dice.GetComponent<HasToolTip>().text = DiceToolTip(housing);
				sortedDices.Add(dice);
			}
			int gridSize = minGridSize;
			while (sortedDices.Count > gridSize * gridSize)
			{
				gridSize++;
			}
			keepGrid.Setup(gridSize, canvas);
			reRollGrid.Setup(gridSize, canvas);
			Assert.IsTrue(math.abs(keepGrid.z - reRollGrid.z) < GRID_Z_TOLERANCE, "keepGrid.z ~= reRollGrid.z");
			dicesHolder.localPosition = Vector3.forward * keepGrid.z;
			// Built-in mods (big islands, visual only): the dice follow the HUD canvases pushed away from the camera.
			DiceKingdoms.Mods.IslandRules.IslandVisuals.PlaceDice(dicesHolder);
		}

		private StructuredText DiceToolTip(BuildingTypeHousing buildingType)
		{
			StructuredText text = new StructuredText($"<size=130%>{(buildingType, Player.LocalPlayer)} {ITextElement.L($"building.{buildingType.name}.name")}<size=100%>\n");
			ResourceAmount[] yields = buildingType.possibleYields;
			for (int i = 0; i < yields.Length; i++)
			{
				text += $"• {yields[i]}\n";
			}
			return text;
		}

		// Building type order of BuildingTypes, then face order.
		private void SortDices()
		{
			sortedDices.Sort(compareDices ??= CompareDices);
		}

		private int CompareDices(BuildingDice lhs, BuildingDice rhs)
		{
			int byBuilding = BuildingKey(lhs.buildingId).CompareTo(BuildingKey(rhs.buildingId));
			int byFace = lhs.faceUp.Index.CompareTo(rhs.faceUp.Index);
			return byBuilding != 0 ? byBuilding : byFace;
		}

		private int BuildingKey(Building.Id buildingId)
		{
			Building? building = Data.Island.grid.GetBuilding(buildingId);
			if (!building.HasValue)
			{
				return -1;
			}
			return Array.IndexOf(buildingTypes.Types, building.GetValueOrDefault().type);
		}

		private void ReOrder()
		{
			SortDices();
			keepGrid.Reset();
			reRollGrid.Reset();
			for (int i = 0; i < sortedDices.Count; i++)
			{
				BuildingDice dice = sortedDices[i];
				switch (dice.state)
				{
					case BuildingDice.State.KEEP:
						dice.Move(ref keepGrid);
						break;
					case BuildingDice.State.RE_ROLL:
						dice.Move(ref reRollGrid);
						break;
					case BuildingDice.State.ROLL:
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}
			ordered = true;
		}

		// Re-roll button. WIRE order: dice dictionary order (insertion = building id order).
		[UsedImplicitly]
		public void OnReRoll()
		{
			rollPositions.Clear();
			reRollIds.Clear();
			foreach (BuildingDice dice in dices.Values)
			{
				if (dice.state == BuildingDice.State.RE_ROLL)
				{
					reRollIds.Add(dice.buildingId);
				}
			}
			Data.ReRoll(reRollIds.ToArray());
		}

		// Random spot of the re-roll grid as far as possible from the other throws of this roll (a few attempts).
		private float2 RollPosition()
		{
			float2 best = float2.zero;
			float bestDistance = float.NegativeInfinity;
			float avoidanceSq = avoidanceDistance * avoidanceDistance;
			int attempts = 0;
			do
			{
				float2 candidate = reRollGrid.RandomWithin;
				float nearest = float.PositiveInfinity;
				for (int i = 0; i < rollPositions.Count; i++)
				{
					float distance = math.distancesq(rollPositions[i], candidate);
					if (!float.IsNaN(distance) && distance <= nearest)
					{
						nearest = distance;
					}
				}
				if (bestDistance < nearest)
				{
					bestDistance = nearest;
					best = candidate;
				}
			}
			while (bestDistance <= avoidanceSq && ++attempts < maxAvoidanceAttempts);
			rollPositions.Add(best);
			return best;
		}

		// Face of the die showing the yield (first matching face), none for a non-housing building or no match.
		private Dice.Face? FaceUp(Building.Id buildingId, ResourceAmount yield)
		{
			Building? building = Data.Island.grid.GetBuilding(buildingId);
			if (!building.HasValue || !(building.GetValueOrDefault().type is BuildingTypeHousing housing))
			{
				return null;
			}
			ResourceAmount[] possibleYields = housing.possibleYields;
			for (int i = 0; i < possibleYields.Length; i++)
			{
				if (possibleYields[i] == yield)
				{
					return Dice.Face.VALUES[i];
				}
			}
			return null;
		}

		private void OnRollResults((Building.Id building, ResourceAmount result)[] results)
		{
			if (isActiveAndEnabled && sortedDices.Count == 0)
			{
				CreateDices();
			}
			for (int i = 0; i < results.Length; i++)
			{
				(Building.Id building, ResourceAmount result) = results[i];
				Dice.Face? faceUp = FaceUp(building, result);
				// Rebuild: a die that was not created is skipped (the original threw).
				if (!faceUp.HasValue || !dices.TryGetValue(building, out BuildingDice dice))
				{
					continue;
				}
				dice.Roll(faceUp.GetValueOrDefault(), RollPosition());
				diceYields[dice] = result;
			}
			UpdateSummary();
			ordered = false;
		}

		// Reconnected client: dice shown at rest with their faces, in the keep grid.
		private void OnRestore((Building.Id building, ResourceAmount result)[] results)
		{
			if (isActiveAndEnabled && sortedDices.Count == 0)
			{
				CreateDices();
			}
			for (int i = 0; i < results.Length; i++)
			{
				(Building.Id building, ResourceAmount result) = results[i];
				Dice.Face? faceUp = FaceUp(building, result);
				if (!faceUp.HasValue || !dices.TryGetValue(building, out BuildingDice dice))
				{
					continue;
				}
				dice.faceUp = faceUp.GetValueOrDefault();
				diceYields[dice] = result;
			}
			SortDices();
			for (int i = 0; i < sortedDices.Count; i++)
			{
				BuildingDice dice = sortedDices[i];
				dice.state = BuildingDice.State.KEEP;
				dice.Restore(ref keepGrid, dice.faceUp);
			}
			UpdateSummary();
		}

		private bool DicesToRoll()
		{
			for (int i = 0; i < sortedDices.Count; i++)
			{
				if (sortedDices[i].state == BuildingDice.State.RE_ROLL)
				{
					return true;
				}
			}
			return false;
		}

		// Click on a die (ACTIVE only): skull dice only play a sound; others toggle between keep and re-roll.
		private void InputSelect(InputAction.CallbackContext context)
		{
			if (!isActiveAndEnabled || TurnPhase.State != PhaseState.ACTIVE)
			{
				return;
			}
			Camera worldCamera = canvas.worldCamera;
			Vector2 mouse = Mouse.current.position.ReadValue();
			if (!Physics.Raycast(worldCamera.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f)), out RaycastHit hit))
			{
				return;
			}
			Dice clicked = hit.collider.GetComponent<Dice>();
			if (clicked == null)
			{
				return;
			}
			for (int i = 0; i < sortedDices.Count; i++)
			{
				BuildingDice dice = sortedDices[i];
				if (dice.dice != clicked)
				{
					continue;
				}
				if (Data.Yield(dice.buildingId).disaster > 0)
				{
					audioSources.Play(skullDiceSound, null);
					return;
				}
				if (dice.state != BuildingDice.State.ROLL)
				{
					audioSources.Play(moveDiceSound, null);
					if (dice.state == BuildingDice.State.RE_ROLL)
					{
						dice.state = BuildingDice.State.KEEP;
						dice.Move(ref keepGrid);
					}
					else
					{
						dice.state = BuildingDice.State.RE_ROLL;
						dice.Move(ref reRollGrid);
					}
					UpdateSummary();
					ordered = false;
				}
				return;
			}
		}

		private void OnEnableResources()
		{
			harvestedDices.Clear();
			harvestedSkulls.Clear();
			harvestedRituals = false;
			harvestedProducers = false;
			resourceHarvestQueue.Clear();
			doneResources = false;
			alreadyCollected = ResourceAmount.ZERO;
		}

		private void OnDisableResources()
		{
			for (int i = 0; i < harvestedResources.Count; i++)
			{
				Pool.Free(harvestedResources[i]);
			}
			harvestedResources.Clear();
		}

		private void UpdateResources()
		{
			if (doneResources)
			{
				return;
			}
			ITurnPhase turnPhase = TurnPhase;
			switch (turnPhase.State)
			{
				case PhaseState.ACTIVE:
					break;
				case PhaseState.SYNC:
					if (!harvestedProducers)
					{
						QueueProducers();
						harvestedProducers = true;
					}
					foreach (BuildingDice dice in dices.Values)
					{
						if (harvestedDices.Contains(dice) || dice.state == BuildingDice.State.ROLL || !dice.dice.Idle)
						{
							continue;
						}
						harvestedDices.Add(dice);
						List<DiceFaceYields.Icon> icons = dice.dice.FaceYields(dice.faceUp).icons;
						for (int i = 0; i < icons.Count; i++)
						{
							if (icons[i].resource != Resource.DISASTER)
							{
								resourceHarvestQueue.Add(icons[i]);
							}
						}
					}
					break;
				case PhaseState.INACTIVE:
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			if (!harvestedRituals && turnPhase.BannerDuration + RITUALS_DELAY < turnPhase.TimeSinceEnter)
			{
				QueueRituals();
				harvestedRituals = true;
			}
			foreach (BuildingDice dice in dices.Values)
			{
				if (harvestedSkulls.Contains(dice) || dice.state == BuildingDice.State.ROLL || !dice.dice.Idle)
				{
					continue;
				}
				bool skull = false;
				List<DiceFaceYields.Icon> icons = dice.dice.FaceYields(dice.faceUp).icons;
				for (int i = 0; i < icons.Count; i++)
				{
					if (icons[i].resource == Resource.DISASTER)
					{
						resourceHarvestQueue.Add(icons[i]);
						skull = true;
					}
				}
				if (skull)
				{
					harvestedSkulls.Add(dice);
				}
			}
			global::Utility.RandomExtensions.Shuffle(ref GameState.random, resourceHarvestQueue);
			LaunchIcons(turnPhase);
			CollectIcons();
			if (harvestedProducers && harvestedDices.Count == dices.Count && resourceHarvestQueue.Count == 0 && harvestedResources.Count == 0)
			{
				doneResources = true;
				((HarvestPhase)Data.turnPhase).AcknowledgeEnd();
			}
		}

		// Producer icons: every point of the summed yield of each producer type, from its icon in the producer bar.
		private void QueueProducers()
		{
			Island island = Data.Island;
			for (int p = 0; p < producers.Count; p++)
			{
				(HarvestProducerIcon icon, BuildingTypeProducer producer) = producers[p];
				ResourceAmount total = ResourceAmount.ZERO;
				foreach (Building building in island.grid.Buildings)
				{
					if ((object)building.type == producer && building.Active)
					{
						total += producer.Yield(island, building);
					}
				}
				Transform from = icon.transform;
				for (int r = 0; r < resources.Length; r++)
				{
					Resource resource = resources[r];
					for (int n = 0; n < total[resource]; n++)
					{
						resourceHarvestQueue.Add(new DiceFaceYields.Icon { resource = resource, transform = from, iconOverride = null });
					}
				}
			}
		}

		// Enemy Rituals: one skull (with the Rituals icon) per active Sorcerer Tower, from that player's summary.
		private void QueueRituals()
		{
			Player owner = Owner;
			foreach (Island island in GameState.islands)
			{
				if (Team.Same(island.Owner, owner))
				{
					continue;
				}
				IList<Technology> technologies = island.statistics.LearntTechnologies;
				for (int t = 0; t < technologies.Count; t++)
				{
					if (!(technologies[t] is RitualsTechnology rituals))
					{
						continue;
					}
					Sprite ritualsIcon = rituals.Icon(island.Skins, island.Owner.Color);
					PlayerSummary summary = playerSummaries.Summary(island.Owner);
					// Rebuild: no summary (PlayerSummaries not done yet) -> no flying icon instead of an exception.
					if (summary == null)
					{
						continue;
					}
					Transform from = summary.transform;
					foreach (Building building in island.grid.Buildings)
					{
						if (!building.Active || building.type.name != BuildingTypeName.SORCERER_TOWER)
						{
							continue;
						}
						for (int n = 0; n < rituals.skullPerSorcererTower; n++)
						{
							resourceHarvestQueue.Add(new DiceFaceYields.Icon { resource = Resource.DISASTER, transform = from, iconOverride = ritualsIcon });
						}
					}
				}
			}
		}

		// Launches queued icons (from the end of the shuffled queue) while their time has come.
		private void LaunchIcons(ITurnPhase turnPhase)
		{
			// As the original: the target survives loop turns, so an icon of a resource without HUD counter flies to
			// the previous icon's target of this frame (none on the first one: dropped).
			float2? end = null;
			while (resourceHarvestQueue.Count >= 1)
			{
				if (resourceHarvestCooldown.HasValue && turnPhase.TimeSinceEnter < resourceHarvestCooldown.GetValueOrDefault())
				{
					return;
				}
				int last = resourceHarvestQueue.Count - 1;
				DiceFaceYields.Icon icon = resourceHarvestQueue[last];
				resourceHarvestQueue.RemoveAt(last);
				Image targetImage = null;
				if (icon.resource == Resource.DISASTER)
				{
					targetImage = disasterGauge.SkullIcon;
				}
				else
				{
					for (int i = 0; i < resourceStorageInterfaces.Length; i++)
					{
						if (resourceStorageInterfaces[i].Resource == icon.resource)
						{
							targetImage = resourceStorageInterfaces[i].Icon;
						}
					}
				}
				if (targetImage != null)
				{
					Vector3 targetLocal = targetImage.canvas.transform.InverseTransformPoint(targetImage.transform.position);
					end = new float2(targetLocal.x, targetLocal.y);
				}
				if (!end.HasValue)
				{
					continue;
				}
				Vector3 viewport = canvas.worldCamera.WorldToViewportPoint(icon.transform.position);
				int2 canvasSize = Interface.CANVAS_SIZE;
				float2 start = new float2((viewport.x - 0.5f) * canvasSize.x, (viewport.y - 0.5f) * canvasSize.y);
				HarvestedResourceVisual visual = Pool.Allocate(harvestedResourceVisualPrefab, harvestedResourcesHolder);
				audioSources.Play(dicePopSound, null);
				visual.Resource = icon.resource;
				if (icon.iconOverride != null)
				{
					visual.Icon = icon.iconOverride;
				}
				visual.SetPath(ref GameState.random, start, end.GetValueOrDefault());
				harvestedResources.Add(visual);
				if (resourceHarvestQueue.Count == 0)
				{
					// The queue ran dry: the next batch is paced from its own start, not from this old cooldown
					// (keeping it made later batches launch all at once).
					resourceHarvestCooldown = null;
					continue;
				}
				float interval;
				switch (turnPhase.State)
				{
					case PhaseState.ACTIVE:
						interval = RESOURCE_INTERVAL;
						break;
					case PhaseState.SYNC:
						interval = math.max(0f, math.min(RESOURCE_INTERVAL, (turnPhase.TimeRemainingSync - minimumResourceFlyTime) / resourceHarvestQueue.Count));
						break;
					case PhaseState.INACTIVE:
						interval = 0f;
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
				float from = resourceHarvestCooldown.HasValue ? resourceHarvestCooldown.GetValueOrDefault() : turnPhase.TimeSinceEnter;
				resourceHarvestCooldown = from + interval;
			}
		}

		// Arrived icons: counter +1 (skull: disaster gauge), sound with a pitch rising with the number collected.
		private void CollectIcons()
		{
			for (int i = 0; i < harvestedResources.Count; i++)
			{
				HarvestedResourceVisual visual = harvestedResources[i];
				if (!visual.Collected)
				{
					continue;
				}
				Pool.Free(visual);
				Resource resource = visual.Resource;
				alreadyCollected[resource] = alreadyCollected[resource] + 1;
				if (resource == Resource.DISASTER)
				{
					disasterGauge.Value = disasterGauge.Value + 1;
					audioSources.Play(skullDiceSound, null);
					continue;
				}
				for (int s = 0; s < resourceStorageInterfaces.Length; s++)
				{
					if (resourceStorageInterfaces[s].Resource == resource)
					{
						resourceStorageInterfaces[s].Increment(1);
					}
				}
				AudioSources.AllocatedSource source = audioSources.Play(harvestResourceSound, null);
				int count = collected++;
				source.Pitch = (collectMaxPitch - collectMinPitch) * (1f - 1f / ((float)count / collectCountMiddlePitch + 1f)) + collectMinPitch;
			}
			harvestedResources.RemoveAll(isCollected);
		}

		private bool DoneResources()
		{
			return harvestedProducers && harvestedDices.Count == dices.Count && resourceHarvestQueue.Count == 0 && harvestedResources.Count == 0;
		}

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			producers.Add((farmProducerIcon, buildingTypes.farm));
			producers.Add((windmillProducerIcon, buildingTypes.windmill));
			producers.Add((cathedralProducerIcon, buildingTypes.cathedral));
			producers.Add((lumberCampIcon, buildingTypes.lumberCamp));
			producers.Add((stoneQuarryIcon, buildingTypes.stoneQuarry));
			producers.Add((fishingShipIcon, buildingTypes.fishingShip));
			onRollResults = OnRollResults;
			onRestore = OnRestore;
			onSelect = InputSelect;
		}

		protected void Update()
		{
			if (sortedDices.Count == 0)
			{
				return;
			}
			HarvestData data = Data;
			int2 reRolls = new int2(data.ReRollsRemaining, data.TotalReRolls);
			if (!shownReRolls.HasValue || math.any(shownReRolls.GetValueOrDefault() != reRolls))
			{
				shownReRolls = reRolls;
				ITextElement.Array count = new StructuredText($"{reRolls.x}/{reRolls.y}").ToTextElement;
				reRollButton.label.SetText(new StructuredText($"{ITextElement.L("harvest.re-roll", count)}"));
			}
			reRollButton.Interactable = data.ReRollsRemaining >= 1 && DicesToRoll() && TurnPhase.State == PhaseState.ACTIVE;
			UpdateDices();
			UpdateResources();
		}

		protected void OnEnable()
		{
			HarvestData data = Data;
			if (data == null)
			{
				return;
			}
			data.onRollResults += onRollResults;
			data.onRestore += onRestore;
			diceYields.Clear();
			selectAction.action.performed += onSelect;
			resourceHarvestCooldown = null;
			OnEnableResources();
		}

		// Island without active housing: nothing to show, the harvest end is acknowledged at once.
		public override void Sync()
		{
			reRollButton.gameObject.SetActive(false);
			if (Data.Island.grid.ActivePopulation == 0)
			{
				((HarvestPhase)Data.turnPhase).AcknowledgeEnd();
			}
		}

		protected void OnDisable()
		{
			background.gameObject.SetActive(false);
			logInterface.CancelShorten(this);
			defaultBuildingSelector.gameObject.SetActive(true);
			tilePointer.gameObject.SetActive(true);
			producersBackground.gameObject.SetActive(false);
			for (int i = 0; i < producers.Count; i++)
			{
				producers[i].icon.gameObject.SetActive(false);
			}
			HarvestData data = Data;
			if (data != null)
			{
				data.onRollResults -= onRollResults;
				data.onRestore -= onRestore;
			}
			foreach (BuildingDice dice in dices.Values)
			{
				Pool.Free(dice.dice);
			}
			dices.Clear();
			sortedDices.Clear();
			rollPositions.Clear();
			shownReRolls = null;
			selectAction.action.performed -= onSelect;
			enoughFoodInterface.gameObject.SetActive(false);
			OnDisableResources();
		}

		// Producer bar: per producer type the number of active buildings, its icon and a tooltip with the yield.
		private void UpdateProducerIcons()
		{
			producersBackground.gameObject.SetActive(true);
			Island island = Data.Island;
			Player localPlayer = Player.LocalPlayer;
			for (int p = 0; p < producers.Count; p++)
			{
				(HarvestProducerIcon icon, BuildingTypeProducer producer) = producers[p];
				List<Building> buildings = producerBuildings;
				buildings.Clear();
				ResourceAmount total = ResourceAmount.ZERO;
				foreach (Building building in island.grid.Buildings)
				{
					if ((object)building.type == producer && building.Active)
					{
						buildings.Add(building);
					}
				}
				int count = buildings.Count;
				icon.gameObject.SetActive(count > 0);
				icon.Icon = localPlayer.Skins.GetBuildingVisualPrefab(producer).Icon(localPlayer.Color);
				icon.Count = count;
				for (int i = 0; i < count; i++)
				{
					total += producer.Yield(island, buildings[i]);
				}
				StructuredText text = new StructuredText($"<size=130%>{(producer, localPlayer)} {ITextElement.L($"building.{producer.name}.name")}<size=100%> ×{count}\n{ITextElement.L("harvest.producer.yield")} {total} = {count}{(producer, localPlayer)} × ");
				icon.ToolTip = text + ProducerFactor(island, producer, buildings);
			}
		}

		private static StructuredText ProducerFactor(Island island, BuildingTypeProducer producer, List<Building> list)
		{
			switch (producer)
			{
				case BuildingTypeProducerFixed fixedProducer:
					return new StructuredText($"{fixedProducer.yield}");
				case BuildingTypeProducerAmplifier amplifier:
				{
					Building[] buildings = list.ToArray();
					Player localPlayer = Player.LocalPlayer;
					if (amplifier.AmplifyFactor < 1)
					{
						float average = amplifier.AverageAmplifiedProximityCount(island, buildings);
						return new StructuredText($"{average}{(amplifier.AmplifiedBuildingType, localPlayer)} × {amplifier.ProximityBonus}{amplifier.YieldResource}");
					}
					return new StructuredText($"{amplifier.AmplifiedCount(island)}{(amplifier.AmplifiedBuildingType, localPlayer)} × {StructuredText.RenderFloat(amplifier.AverageFactor(island, buildings), 1)}{amplifier.YieldResource}");
				}
				case BuildingTypeProducerNature nature:
					return new StructuredText($"{StructuredText.RenderFloat(nature.AverageYield(island, list.ToArray()), 1)}{nature.YieldResource}");
				default:
					throw new ArgumentException();
			}
		}

		// Gains still to come per HUD counter (total minus dice to re-roll / rolling, minus icons already arrived) and
		// the food sign: min(stored food + food gain, capacity) - population.
		private void UpdateSummary()
		{
			HarvestData data = Data;
			ResourceAmount total = data.TotalYields;
			for (int i = 0; i < sortedDices.Count; i++)
			{
				BuildingDice dice = sortedDices[i];
				if (dice.state != BuildingDice.State.KEEP)
				{
					total -= diceYields[dice];
				}
			}
			ResourceAmount remaining = total - alreadyCollected;
			for (int i = 0; i < resourceStorageInterfaces.Length; i++)
			{
				ResourceStorageInterface storage = resourceStorageInterfaces[i];
				storage.Gain = remaining[storage.Resource];
			}
			enoughFoodInterface.gameObject.SetActive(true);
			Island island = data.Island;
			ResourceStorage stored = island.statistics.Storage;
			int food = stored.stored.food + total.food;
			int capacity = stored.capacity.food;
			if (capacity <= food)
			{
				food = capacity;
			}
			enoughFoodInterface.FoodSurplus = food - island.grid.Population;
		}
	}
}
