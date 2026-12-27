using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Utility.UI;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Combat phase HUD. ACTIVE: plan attacks - select an enemy building (BuildingSelector), point a water/sand tile
	// on that island: a ship preview shows the nearest valid landing spot, click plans the attack with the slider
	// counts (one free dock, the last in the list). Planned attacks of previewed islands show a ship and a target
	// cursor. SYNC: every deployment ship leaves its dock (a pooled copy replaces the dock ship), sails to its
	// landing spot within the start delay and later sails back with the survivors.
	public class CombatInterface : PhaseInterface<CombatData, CombatIslandState>
	{
		[SerializeField]
		[Header("References")]
		private BuildingSelector buildingSelector;

		[SerializeField]
		private TilePointer tilePointer;

		[SerializeField]
		private RectTransform planFrame;

		[SerializeField]
		private Unit.Family[] countFamilies;

		[SerializeField]
		private Image[] countIcons;

		[SerializeField]
		private Slider[] countSliders;

		[SerializeField]
		private Label[] countLabels;

		[SerializeField]
		private Label availableUnitsLabel;

		[SerializeField]
		private Label availableDocksLabel;

		[SerializeField]
		private Label warnLabel;

		[SerializeField]
		private TileCursor cursorPrefab;

		[SerializeField]
		private Transform cursorsHolder;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private CursorVariation attackCursor;

		[SerializeField]
		private CursorVariation attackInvalidCursor;

		[SerializeField]
		private CursorVariation shipCursor;

		[SerializeField]
		private CursorVariation shipInvalidCursor;

		[SerializeField]
		[Header("Constants")]
		private ColoredPaperUtils.TintColors deploymentPreviewShipColor;

		private ShipVisual shipPreview;

		private readonly List<TileCursor> cursors = new List<TileCursor>();

		private readonly List<ShipVisual> shipPreviews = new List<ShipVisual>();

		private CursorHelper.Override? cursorOverride;

		private Dictionary<Island, IslandGrid.Layer<bool>> layersShipOccupied = new Dictionary<Island, IslandGrid.Layer<bool>>();

		private Dictionary<Island, List<int2>> shores = new Dictionary<Island, List<int2>>();

		private Dictionary<Island, IslandGrid.Layer<int2>> layersConnectedComponents = new Dictionary<Island, IslandGrid.Layer<int2>>();

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference selectAction;

		private int[] unitCounts;

		private int[] savedWeights;

		// Rebuild: cached delegates (no allocation per subscription) and the last warning shown.
		private Action<CombatData, CombatData.AttackPlan> onPlanAttack;

		private Action<CombatData, float> onPrepareCombat;

		private Action<InputAction.CallbackContext> inputSelect;

		private bool inputSubscribed;

		private string shownWarning;

		private static readonly Vector3 PREVIEW_DROP = new Vector3(0f, 0.5f, 0f);

		// As in the original: only WinInterface returns false.
		public override bool AllowSkip => true;

		protected void Awake()
		{
			unitCounts = new int[countFamilies.Length];
			savedWeights = new int[countFamilies.Length];
			for (int i = 0; i < countFamilies.Length; i++)
			{
				int familyIndex = i;
				savedWeights[i] = 1;
				countSliders[i].onValueChanged.AddListener(value => SetUnitCountClampOthers(familyIndex, (int)Math.Round(value)));
			}
			onPlanAttack = OnPlanAttack;
			onPrepareCombat = OnPrepareCombat;
			inputSelect = InputSelect;
		}

		// The local player's ship preview (its particle children off), hidden until pointing.
		public override void OnDataInit()
		{
			base.OnDataInit();
			Player local = Player.LocalPlayer;
			if (local == null)
			{
				return;
			}
			shipPreview = Pool.Allocate(local.Skins.GetShipVisualPrefab(), transform);
			if (shipPreview.ColoredPaper != null)
			{
				shipPreview.ColoredPaper.PlayerColor = local.Color;
			}
			ParticleSystem[] particles = shipPreview.GetComponentsInChildren<ParticleSystem>();
			for (int i = 0; i < particles.Length; i++)
			{
				particles[i].gameObject.SetActive(false);
			}
			shipPreview.gameObject.SetActive(false);
		}

		private TileCursor AddTargetCursor(CombatData attacker, Island island, Building target)
		{
			TileCursor cursor = Pool.Allocate(cursorPrefab, cursorsHolder);
			Transform gridTransform = island.grid.transform;
			cursor.transform.SetPositionAndRotation(gridTransform.TransformPoint(Vector3.zero), gridTransform.rotation);
			cursor.Color = DiceKingdoms.Mods.TweaksFeature.ColorOf(attacker.Owner);
			cursor.SetTiles(new List<int2>(target.Positions()).ToArray());
			return cursor;
		}

		private void RemoveCursors()
		{
			for (int i = 0; i < cursors.Count; i++)
			{
				cursors[i].Reset();
				Pool.Free(cursors[i]);
			}
			cursors.Clear();
			for (int i = 0; i < shipPreviews.Count; i++)
			{
				Pool.Free(shipPreviews[i]);
			}
			shipPreviews.Clear();
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.GetValueOrDefault());
				cursorOverride = null;
			}
		}

		private bool AnyOtherFamilyUnlocked(int familyIndex)
		{
			for (int i = 0; i < countFamilies.Length; i++)
			{
				if (i != familyIndex && Data.IsSoldierFamilyUnlocked(countFamilies[i]))
				{
					return true;
				}
			}
			return false;
		}

		// Units one ship can take now: min(ship capacity, soldiers not planned yet), 0 without a dock or family.
		private int AvailableFor(int familyIndex)
		{
			if (Data.AvailableDocks.Count > 0 && Data.IsSoldierFamilyUnlocked(countFamilies[familyIndex]))
			{
				return math.min(Island.statistics.ShipCapacity, Data.UnDeployedUnits);
			}
			return 0;
		}

		// Slider moved: this family takes the count (at least 1 when it is the only family), the others shrink to
		// fit; the new counts become the saved weights.
		private void SetUnitCountClampOthers(int familyIndex, int count)
		{
			bool otherUnlocked = AnyOtherFamilyUnlocked(familyIndex);
			int available = AvailableFor(familyIndex);
			int value = 0;
			if (available > 0)
			{
				value = math.min(count, available);
				if (value < (otherUnlocked ? 0 : 1))
				{
					value = otherUnlocked ? 0 : 1;
				}
			}
			DoSetUnitCount(familyIndex, value, available > 0);
			for (int i = 0; i < countFamilies.Length; i++)
			{
				if (i != familyIndex && Data.IsSoldierFamilyUnlocked(countFamilies[i]))
				{
					SetUnitCountClampSelf(i, unitCounts[i]);
				}
				if (available > 0)
				{
					savedWeights[i] = unitCounts[i];
				}
			}
		}

		// This family takes at most what the others leave (at least 1 when the others have none).
		private void SetUnitCountClampSelf(int familyIndex, int count)
		{
			int others = 0;
			for (int i = 0; i < countFamilies.Length; i++)
			{
				if (i != familyIndex)
				{
					others += unitCounts[i];
				}
			}
			int available = AvailableFor(familyIndex);
			int room = available - others;
			if (room < 1)
			{
				count = 0;
			}
			else
			{
				count = math.min(count, room);
				if (count < (others < 1 ? 1 : 0))
				{
					count = others < 1 ? 1 : 0;
				}
			}
			DoSetUnitCount(familyIndex, count, available > 0);
		}

		private void DoSetUnitCount(int familyIndex, int unitCount, bool available)
		{
			unitCounts[familyIndex] = unitCount;
			Slider slider = countSliders[familyIndex];
			slider.interactable = available;
			slider.SetValueWithoutNotify(unitCount);
			countLabels[familyIndex].SetText(available ? new StructuredText($"{unitCount}") : StructuredText.EMPTY);
			availableUnitsLabel.SetText(new StructuredText($"{Data.UnDeployedUnits}"));
			availableDocksLabel.SetText(new StructuredText($"{Data.AvailableDocks.Count}"));
		}

		// Counts from the saved weights (share of a full ship), then every family clamped twice to a full ship.
		private void SetWeightedUnitCounts()
		{
			for (int i = 0; i < unitCounts.Length; i++)
			{
				unitCounts[i] = 0;
			}
			int weights = 0;
			for (int i = 0; i < savedWeights.Length; i++)
			{
				weights += savedWeights[i];
			}
			if (weights == 0)
			{
				weights = 1;
			}
			int capacity = Island.statistics.ShipCapacity;
			for (int i = 0; i < countFamilies.Length; i++)
			{
				unitCounts[i] = capacity * savedWeights[i] / weights;
			}
			for (int pass = 0; pass < 2; pass++)
			{
				for (int i = 0; i < countFamilies.Length; i++)
				{
					SetUnitCountClampSelf(i, Island.statistics.ShipCapacity);
				}
			}
		}

		// Enabled with the phase: listens to every island's plans and combat start, rescans the ship routes and
		// computes the landing helpers of every island.
		protected void OnEnable()
		{
			if (Data == null)
			{
				return;
			}
			GameState gameState = Data.GameState;
			CombatPhase phase = gameState.combatPhase;
			foreach (Island island in gameState.islands)
			{
				CombatData data = phase.Data(island);
				data.OnPlanAttack += onPlanAttack;
				data.OnPrepareCombat += onPrepareCombat;
			}
			SubscribeInput(true);
			planFrame.gameObject.SetActive(true);
			ShipPathfinding.Scan();
			foreach (Island island in gameState.islands)
			{
				int2 size = island.grid.size;
				if (!layersShipOccupied.TryGetValue(island, out IslandGrid.Layer<bool> occupied) || !occupied.Size.Equals(size))
				{
					layersShipOccupied[island] = new IslandGrid.Layer<bool>(size);
				}
				else
				{
					occupied.Fill(false);
				}
				if (!layersConnectedComponents.TryGetValue(island, out IslandGrid.Layer<int2> components) || !components.Size.Equals(size))
				{
					components = new IslandGrid.Layer<int2>(size);
					layersConnectedComponents[island] = components;
				}
				CombatPhase.ComputeConnectedComponents(island, components);
				if (!shores.TryGetValue(island, out List<int2> list))
				{
					list = new List<int2>();
					shores[island] = list;
				}
				list.Clear();
				CombatPhase.ComputeShore(island, list);
			}
		}

		private void SubscribeInput(bool subscribe)
		{
			if (selectAction == null || subscribe == inputSubscribed)
			{
				return;
			}
			inputSubscribed = subscribe;
			if (subscribe)
			{
				selectAction.action.performed += inputSelect;
			}
			else
			{
				selectAction.action.performed -= inputSelect;
			}
		}

		public override void Enter()
		{
			base.Enter();
			int capacity = Island.statistics.ShipCapacity;
			for (int i = 0; i < countFamilies.Length; i++)
			{
				countSliders[i].maxValue = capacity;
				UnitVisual prefab = Owner.Skins.GetUnitVisualPrefab(Data.SoldierFamilyUnitType(countFamilies[i]));
				countIcons[i].sprite = prefab.icons[Data.Owner.Color.Index];
			}
			SetWeightedUnitCounts();
		}

		public override void Sync()
		{
			EndPlanning();
		}

		protected void OnDisable()
		{
			if (Data != null)
			{
				GameState gameState = Data.GameState;
				CombatPhase phase = gameState.combatPhase;
				foreach (Island island in gameState.islands)
				{
					CombatData data = phase.Data(island);
					data.OnPlanAttack -= onPlanAttack;
					data.OnPrepareCombat -= onPrepareCombat;
				}
			}
			EndPlanning();
		}

		private void EndPlanning()
		{
			SubscribeInput(false);
			planFrame.gameObject.SetActive(false);
			tilePointer.Reset();
			RemoveCursors();
			if (shipPreview != null)
			{
				shipPreview.gameObject.SetActive(false);
			}
		}

		// Nearest shore tile (to the pointed tile) where the ship can land for this target.
		private GridTransform? ClosestValidDebarkTransform(TilePointer.Selection selection, Building target)
		{
			Island island = selection.island;
			List<int2> list = shores[island];
			CombatPhase.IntroSort.Sort(list, selection.position);
			IslandGrid.Layer<bool> occupied = layersShipOccupied[island];
			IslandGrid.Layer<int2> components = layersConnectedComponents[island];
			for (int i = 0; i < list.Count; i++)
			{
				GridTransform? transform = Deployment.Ship.DebarkTransform(island, occupied, components, list[i], target.transform.position);
				if (transform.HasValue)
				{
					return transform;
				}
			}
			return null;
		}

		private void Warn(string key)
		{
			if (shownWarning == key)
			{
				return;
			}
			shownWarning = key;
			warnLabel.SetText(new StructuredText($"{ITextElement.L("combat.warn." + key)}"));
		}

		// As in the original (every frame while ACTIVE): warning text, pointer style, ship preview and mouse cursor.
		private void UpdatePlanning()
		{
			bool previewShown = false;
			CombatData data = Data;
			if (data.AvailableDocks.Count == 0)
			{
				Warn("no-ship");
				tilePointer.CurrentStyle = TilePointer.Style.INVALID;
			}
			else if (data.UnDeployedUnits == 0)
			{
				Warn("no-unit");
				tilePointer.CurrentStyle = TilePointer.Style.INVALID;
			}
			else
			{
				BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
				Building? target = null;
				Island targetIsland = null;
				if (selected.HasValue)
				{
					targetIsland = selected.GetValueOrDefault().island;
					target = targetIsland.grid.GetBuilding(selected.GetValueOrDefault().buildingId);
				}
				if (!target.HasValue)
				{
					Warn("no-target");
					tilePointer.CurrentStyle = TilePointer.Style.NEUTRAL;
				}
				else if (Team.Same(targetIsland.Owner, data.Owner))
				{
					Warn("target-friendly");
					tilePointer.CurrentStyle = TilePointer.Style.NEUTRAL;
				}
				else
				{
					TilePointer.Selection? pointed = tilePointer.selection;
					if (!pointed.HasValue)
					{
						Warn("no-tile");
					}
					else if (pointed.GetValueOrDefault().island != targetIsland)
					{
						Warn("target-other-island");
						tilePointer.CurrentStyle = TilePointer.Style.INVALID;
					}
					else
					{
						int2 position = pointed.GetValueOrDefault().position;
						IslandGrid grid = targetIsland.grid;
						if (grid.Ground(position).IsWaterOrSand() && !grid.BuildingAt(position).HasValue)
						{
							shipPreview.gameObject.SetActive(true);
							GridTransform? closest = ClosestValidDebarkTransform(pointed.GetValueOrDefault(), target.GetValueOrDefault());
							bool valid = true;
							GridTransform transform = closest ?? Deployment.Ship.BestDebarkTransform(targetIsland, layersShipOccupied[targetIsland], layersConnectedComponents[targetIsland], position, target.GetValueOrDefault().transform.position, out valid);
							Transform previewTransform = shipPreview.transform;
							transform.Apply(previewTransform, grid.transform);
							previewTransform.position -= PREVIEW_DROP;
							if (!valid)
							{
								Warn("cannot-debark");
								tilePointer.CurrentStyle = TilePointer.Style.INVALID;
							}
							else
							{
								Warn("confirm");
								tilePointer.CurrentStyle = TilePointer.Style.VALID;
							}
							shipPreview.ColoredPaper.Tint(tilePointer.PreviewTint);
							previewShown = true;
						}
						else
						{
							Warn("no-tile");
							tilePointer.CurrentStyle = TilePointer.Style.NEUTRAL;
						}
					}
				}
			}
			UpdateCursor();
			if (!previewShown && shipPreview != null)
			{
				shipPreview.gameObject.SetActive(false);
			}
		}

		// Mouse cursor over an enemy island: ship (valid when the selected target is on that island) over free
		// water/sand, attack over a building, attack-invalid elsewhere.
		private void UpdateCursor()
		{
			CursorVariation variation = null;
			TilePointer.Selection? pointed = tilePointer.selection;
			if (pointed.HasValue)
			{
				Island island = pointed.GetValueOrDefault().island;
				int2 position = pointed.GetValueOrDefault().position;
				if (Team.Different(island.Owner, Data.Owner))
				{
					IslandGrid grid = island.grid;
					if (grid.Ground(position).IsWaterOrSand() && !grid.BuildingAt(position).HasValue)
					{
						BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
						variation = selected.HasValue && selected.GetValueOrDefault().island == island ? shipCursor : shipInvalidCursor;
					}
					else
					{
						variation = grid.BuildingAt(position).HasValue ? attackCursor : attackInvalidCursor;
					}
				}
			}
			CursorVariation current = cursorOverride.HasValue ? cursorOverride.GetValueOrDefault().Variation : null;
			if (current == variation)
			{
				return;
			}
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.GetValueOrDefault());
			}
			cursorOverride = variation != null ? CursorHelper.StartOverride(variation) : (CursorHelper.Override?)null;
		}

		// As in the original: every attack ship (deployments of other islands) leaves its dock.
		private void OnPrepareCombat(CombatData data, float delay)
		{
			List<Deployment> deployments = data.Deployments;
			for (int d = 0; d < deployments.Count; d++)
			{
				Deployment deployment = deployments[d];
				Island attackerIsland = GameState.Island(deployment.Owner);
				if (attackerIsland == data.Island)
				{
					continue;
				}
				BuildingVisual dockVisual = attackerIsland != null ? attackerIsland.grid.GetBuildingVisual(deployment.SourceBuilding) : null;
				ShipVisual dockShip = dockVisual != null ? dockVisual.GetComponentInChildren<ShipVisual>() : null;
				if (dockShip == null)
				{
					Building? source = attackerIsland != null ? attackerIsland.grid.GetBuilding(deployment.SourceBuilding) : null;
					Debug.LogError(string.Format("Deployment ship not found: building-id={0} ", deployment.SourceBuilding.value)
						+ "building-type=" + (source.HasValue ? source.GetValueOrDefault().type.ToString() : "<null>")
						+ " building-visual=" + (dockVisual != null ? dockVisual.name : "<null>"));
					continue;
				}
				Player owner = deployment.Owner;
				dockShip.transform.GetPositionAndRotation(out Vector3 dockPosition, out Quaternion dockRotation);
				TempEffects tempEffects = TempEffects.Instance;
				ShipVisual ship = Pool.Allocate(owner.Skins.GetShipVisualPrefab(), dockPosition, dockRotation, tempEffects != null ? tempEffects.transform : null);
				ship.ColoredPaper.Owner = owner;
				ship.ColoredPaper.Tint(ColoredPaperUtils.TintColors.DEFAULT);
				// The landed ship's placement, from its walkable cells; the first figures stand on the landing cells.
				GridTransform shipTransform = GridTransform.SolveCombat(Deployment.Ship.LOCAL_WALKABLE, deployment.Walkable);
				int2[] deploy = deployment.Deploy;
				int typeIndex = 0;
				int inType = 0;
				for (int i = 0; i < deploy.Length; i++)
				{
					while (inType >= deployment.Counts[typeIndex])
					{
						typeIndex++;
						inType = 0;
					}
					ship.AddUnitVisual(shipTransform.InverseTransformCombat(deploy[i]), owner.Skins.GetUnitVisualPrefab(deployment.UnitTypes[typeIndex]));
					inType++;
				}
				Transform islandTransform = data.Island.transform;
				float2 center = (float2)shipTransform.position + 0.5f;
				Vector3 destination = islandTransform.TransformPoint(new Vector3(center.x, -0.5f, center.y));
				int2 forward = shipTransform.TransformVector(new int2(0, 1));
				Vector3 destinationForward = islandTransform.TransformDirection(new Vector3(forward.x, 0f, forward.y));
				bool arriveOnSand = data.Island.grid.Ground(shipTransform.Transform(Deployment.Ship.LOCAL_DEBARK)).IsWaterOrSand();
				ship.SailAttack(dockShip, destination, destinationForward, delay, arriveOnSand);
				deployment.ShipVisual = ship;
				deployment.OnLeave += survivors =>
				{
					for (int i = 0; i < survivors.Length; i++)
					{
						UnitVisual visual = data.CombatGrid.GetUnitVisual(survivors[i]);
						if (visual != null)
						{
							ship.AddUnitVisual(visual);
						}
					}
					ship.SailBack(CombatData.DEBARK_DELAY);
				};
			}
		}

		protected void Update()
		{
			if (Data != null && TurnPhase.State == PhaseState.ACTIVE)
			{
				UpdatePlanning();
			}
		}

		// As in the original: a planned attack of a previewed island shows its ship and target cursor; the local
		// player's own plan also takes the landing spot and re-clamps the counts.
		private void OnPlanAttack(CombatData attacker, CombatData.AttackPlan plan)
		{
			if (!attacker.Preview || TurnPhase.State != PhaseState.ACTIVE)
			{
				return;
			}
			Island island = plan.island;
			Building? target = island.grid.GetBuilding(plan.target);
			if (!target.HasValue)
			{
				return;
			}
			GridTransform? found = ClosestValidDebarkTransform(new TilePointer.Selection { island = island, position = plan.shipPosition }, target.GetValueOrDefault());
			if (!found.HasValue)
			{
				return;
			}
			GridTransform transform = found.GetValueOrDefault();
			if (attacker == Data)
			{
				IslandGrid.Layer<bool> occupied = layersShipOccupied[island];
				(int2 position, bool acceptSand)[] footprint = Deployment.Ship.LOCAL_OCCUPIED_ISLAND;
				for (int i = 0; i < footprint.Length; i++)
				{
					occupied[transform.Transform(footprint[i].position)] = true;
				}
				for (int i = 0; i < countFamilies.Length; i++)
				{
					SetUnitCountClampSelf(i, unitCounts[i]);
				}
			}
			Player owner = attacker.Owner;
			shipPreview.transform.GetPositionAndRotation(out Vector3 previewPosition, out Quaternion previewRotation);
			ShipVisual ship = Pool.Allocate(owner.Skins.GetShipVisualPrefab(), previewPosition, previewRotation, cursorsHolder);
			transform.Apply(ship.transform, island.grid.transform);
			ship.transform.position -= PREVIEW_DROP;
			ship.ColoredPaper.Owner = owner;
			ship.ColoredPaper.Tint(attacker == Data ? deploymentPreviewShipColor : TilePointer.PreviewTintFromColor(DiceKingdoms.Mods.TweaksFeature.ColorOf(owner)));
			shipPreviews.Add(ship);
			cursors.Add(AddTargetCursor(attacker, island, target.GetValueOrDefault()));
		}

		// As in the original: plans the attack on the pointed tile with the slider counts and the last free dock.
		private void InputSelect(InputAction.CallbackContext context)
		{
			if (!isActiveAndEnabled)
			{
				return;
			}
			CombatData data = Data;
			if (data.AvailableDocks.Count == 0 || data.UnDeployedUnits == 0)
			{
				return;
			}
			BuildingSelector.BuildingOnIsland? selected = buildingSelector.SelectedBuilding;
			if (!selected.HasValue)
			{
				return;
			}
			Island targetIsland = selected.GetValueOrDefault().island;
			Building.Id targetId = selected.GetValueOrDefault().buildingId;
			Building? target = targetIsland.grid.GetBuilding(targetId);
			if (!target.HasValue || Team.Same(targetIsland.Owner, data.Island.Owner))
			{
				return;
			}
			TilePointer.Selection? pointed = tilePointer.selection;
			if (!pointed.HasValue || pointed.GetValueOrDefault().island != targetIsland)
			{
				return;
			}
			int2 position = pointed.GetValueOrDefault().position;
			IslandGrid grid = targetIsland.grid;
			if (!grid.Ground(position).IsWaterOrSand() || grid.BuildingAt(position).HasValue)
			{
				return;
			}
			if (!ClosestValidDebarkTransform(pointed.GetValueOrDefault(), target.GetValueOrDefault()).HasValue)
			{
				return;
			}
			(Unit.Family unitFamily, int count)[] counts = new (Unit.Family, int)[math.min(countFamilies.Length, unitCounts.Length)];
			for (int i = 0; i < counts.Length; i++)
			{
				counts[i] = (countFamilies[i], unitCounts[i]);
			}
			List<Building.Id> docks = data.AvailableDocks;
			data.PlanAttack(new CombatData.AttackPlan(targetIsland, position, targetId, counts, docks[docks.Count - 1]));
		}
	}
}
