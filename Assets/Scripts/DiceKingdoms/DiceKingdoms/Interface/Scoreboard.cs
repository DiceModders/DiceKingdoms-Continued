using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Utility.Input;

namespace DiceKingdoms.Interface
{
	// Scoreboard modal (held key or button): one row group per team, rows sorted at every phase enter (winner, then
	// population, defeated last), combat summaries during combat, and the win-condition progress.
	public class Scoreboard : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private ScoreboardRow rowPrefab;

		[SerializeField]
		private ScoreboardRowGroup rowGroupPrefab;

		[SerializeField]
		private GameObject rowGroupSeparatorPrefab;

		[SerializeField]
		private ScoreboardCombatSummary combatSummaryPrefab;

		[SerializeField]
		private RectTransform modalVisual;

		[SerializeField]
		private GameObject background;

		[SerializeField]
		private GameObject[] disableWhenActive;

		[SerializeField]
		private Camera camera;

		[SerializeField]
		private LayerMask cameraDisableLayersWhenActive;

		[SerializeField]
		private RectTransform rowsHolder;

		[SerializeField]
		private RectTransform combatSummariesHolder;

		[SerializeField]
		private GameObject winConditions;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private PlayerColors playerColors;

		[Header("Win Conditions")]
		[SerializeField]
		private Label objectiveMilitary;

		[SerializeField]
		private Label missingMilitary;

		[SerializeField]
		private Label objectiveWonder;

		[SerializeField]
		private Label missingWonder;

		[SerializeField]
		private Image iconWonder;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference scoreboardAction;

		[SerializeField]
		private BaseButton scoreboardButton;

		private Interface @interface;

		private bool scoreboardActive;

		private readonly List<ScoreboardRowGroup> rowGroups = new List<ScoreboardRowGroup>();

		private readonly List<GameObject> rowGroupSeparators = new List<GameObject>();

		private StatefulText<(int defeated, int total)> missingMilitaryStateful;

		private StatefulText<(bool enabled, int maxOtherWonders)> objectiveWonderStateful;

		private StatefulText<(bool enabled, ResourceAmount missing, int selfWonders, int maxOtherWonders, int winDelay)> missingWonderStateful;

		// Rebuild: cached callbacks, sort state and the combat events subscribed in Populate.
		private Action<InputAction.CallbackContext> inputScoreboard;

		private Action<CombatGrid> onCombatStart;

		private Action onEnterPhase;

		private Comparison<ScoreboardRowGroup> groupComparison;

		private Func<Island, int> islandScore;

		private WinPhase.WinState? sortWinState;

		private readonly List<CombatData> subscribedCombat = new List<CombatData>();

		private readonly Dictionary<Team, ScoreboardRowGroup> groupsByTeam = new Dictionary<Team, ScoreboardRowGroup>();

		private readonly List<Player> attackers = new List<Player>();

		private GameState GameState { get; set; }

		public bool ScoreboardActive
		{
			get
			{
				return scoreboardActive;
			}
			set
			{
				scoreboardActive = value;
				RefreshActive();
			}
		}

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			GameState = FindObjectOfType<GameState>();
			inputScoreboard = InputScoreboard;
			onCombatStart = OnCombatStart;
			onEnterPhase = SortAndClearCombat;
			groupComparison = CompareGroups;
			islandScore = Score;
			scoreboardButton.onClick += ToggleScoreboard;
			GameState.onEnterPhase += onEnterPhase;
			objectiveMilitary.SetText(new StructuredText($"{ITextElement.L("information.objective.military")}"));
			missingMilitaryStateful = new StatefulText<(int defeated, int total)>((0, 0), state =>
				new StructuredText($"{ITextElement.L("information.objective.military.missing", new ITextElement.Integer { value = state.defeated }, new ITextElement.Integer { value = state.total })}"));
			missingMilitaryStateful.Bind(missingMilitary);
			objectiveWonderStateful = new StatefulText<(bool enabled, int maxOtherWonders)>((false, 0), state => state.enabled
				? new StructuredText($"{ITextElement.L("information.objective.wonder", new ITextElement.Integer { value = state.maxOtherWonders })}")
				: StructuredText.EMPTY);
			objectiveWonderStateful.Bind(objectiveWonder);
			missingWonderStateful = new StatefulText<(bool enabled, ResourceAmount missing, int selfWonders, int maxOtherWonders, int winDelay)>(
				(false, ResourceAmount.ZERO, 0, 0, 0), RenderMissingWonder);
			missingWonderStateful.Bind(missingWonder);
		}

		protected void OnDestroy()
		{
			if (GameState != null)
			{
				GameState.onEnterPhase -= onEnterPhase;
			}
		}

		private static StructuredText RenderMissingWonder((bool enabled, ResourceAmount missing, int selfWonders, int maxOtherWonders, int winDelay) state)
		{
			if (!state.enabled)
			{
				return new StructuredText($"{ITextElement.L("information.objective.wonder.missing.disabled")}");
			}
			if (state.selfWonders <= state.maxOtherWonders)
			{
				if (state.missing.Total < 1)
				{
					return new StructuredText($"{ITextElement.L("information.objective.wonder.missing.ready")}");
				}
				return new StructuredText($"{ITextElement.L("information.objective.wonder.missing", ITextElement.T($"{state.missing}"))}");
			}
			if (state.winDelay < 1)
			{
				return new StructuredText($"{ITextElement.L("information.objective.wonder.missing.will-win")}");
			}
			return new StructuredText($"{ITextElement.L("information.objective.wonder.missing.will-win-turns", new ITextElement.Integer { value = state.winDelay })}");
		}

		private void ToggleScoreboard()
		{
			ScoreboardActive = !ScoreboardActive;
		}

		// One group per team (owner's team in team mode, else the first team), rows in islands order, separators
		// between groups, combat start events of every island.
		private void Populate()
		{
			bool teams = GameState.LobbySettings.Teams;
			groupsByTeam.Clear();
			foreach (Island island in GameState.islands)
			{
				Team team = teams ? island.Owner.Color.Team : playerColors.Teams[0];
				if (!groupsByTeam.TryGetValue(team, out ScoreboardRowGroup group))
				{
					group = Instantiate(rowGroupPrefab, rowsHolder);
					groupsByTeam.Add(team, group);
					rowGroups.Add(group);
				}
				ScoreboardRow row = Instantiate(rowPrefab, group.transform);
				row.Island = island;
				group.Add(row);
			}
			for (int i = 0; i < rowGroups.Count - 1; i++)
			{
				rowGroupSeparators.Add(Instantiate(rowGroupSeparatorPrefab, rowsHolder));
			}
			foreach (Island island in GameState.islands)
			{
				CombatData data = GameState.combatPhase.Data(island);
				data.OnCombatStart += onCombatStart;
				subscribedCombat.Add(data);
			}
		}

		private void Clear()
		{
			for (int i = rowsHolder.childCount - 1; i >= 0; i--)
			{
				Destroy(rowsHolder.GetChild(i).gameObject);
			}
			rowGroups.Clear();
			rowGroupSeparators.Clear();
			ClearCombatSummaries();
			for (int i = 0; i < subscribedCombat.Count; i++)
			{
				subscribedCombat[i].OnCombatStart -= onCombatStart;
			}
			subscribedCombat.Clear();
		}

		private void ClearCombatSummaries()
		{
			for (int i = combatSummariesHolder.childCount - 1; i >= 0; i--)
			{
				Destroy(combatSummariesHolder.GetChild(i).gameObject);
			}
		}

		// One summary per distinct attacking player (deployment owners other than the defender).
		private void OnCombatStart(CombatGrid combatGrid)
		{
			// Built-in mods (Tweaks anonymous attacks): no attack summaries (the mod skips the whole method).
			if (DiceKingdoms.Mods.TweaksFeature.AnonymousActive)
			{
				return;
			}
			attackers.Clear();
			Player defender = combatGrid.Owner;
			foreach (Deployment deployment in combatGrid.Deployments)
			{
				Player owner = deployment.Owner;
				if (owner != defender && !attackers.Contains(owner))
				{
					attackers.Add(owner);
				}
			}
			for (int i = 0; i < attackers.Count; i++)
			{
				ScoreboardCombatSummary summary = Instantiate(combatSummaryPrefab, combatSummariesHolder);
				summary.Attacker = attackers[i];
				summary.CombatGrid = combatGrid;
			}
		}

		protected void Start()
		{
			iconWonder.sprite = @interface.Island.Skins.GetBuildingVisualPrefab(buildingTypes.wonder).Icon(@interface.Owner.Color);
		}

		// While shown: win conditions (hidden when no other player is alive), defeated enemies, wonder race.
		protected void Update()
		{
			if (!modalVisual.gameObject.activeInHierarchy)
			{
				return;
			}
			Island own = @interface.Island;
			bool othersAlive = false;
			foreach (Island island in GameState.islands)
			{
				if (island != own && !island.Owner.IsDefeated)
				{
					othersAlive = true;
					break;
				}
			}
			winConditions.SetActive(othersAlive);
			if (!othersAlive)
			{
				return;
			}
			int total = 0;
			int defeated = 0;
			foreach (Island island in GameState.islands)
			{
				if (!Team.Same(island.Owner, own.Owner))
				{
					total++;
					if (island.Owner.IsDefeated)
					{
						defeated++;
					}
				}
			}
			missingMilitaryStateful.State = (defeated, total);
			int selfWonders = CountWonders(own);
			int maxOtherWonders = -1;
			foreach (Island island in GameState.islands)
			{
				if (island != own && !island.Owner.IsDefeated)
				{
					maxOtherWonders = Math.Max(maxOtherWonders, CountWonders(island));
				}
			}
			ResourceAmount missing = ResourceAmount.Max(buildingTypes.wonder.cost - own.statistics.Storage.stored, ResourceAmount.ZERO);
			WinPhase.WinState? winState = GameState.winPhase.CheckWin();
			int winDelay = winState.HasValue ? winState.GetValueOrDefault().turn - GameState.TurnCounter : 0;
			bool enabled = GameState.LobbySettings.WonderVictory;
			objectiveWonderStateful.State = (enabled, maxOtherWonders);
			missingWonderStateful.State = (enabled, missing, selfWonders, maxOtherWonders, winDelay);
		}

		private static int CountWonders(Island island)
		{
			int count = 0;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type is BuildingTypeWonder)
				{
					count++;
				}
			}
			return count;
		}

		protected void OnEnable()
		{
			scoreboardAction.action.AddCallback(inputScoreboard);
			Populate();
		}

		protected void OnDisable()
		{
			scoreboardAction.action.RemoveCallback(inputScoreboard);
			Clear();
		}

		private void RefreshActive()
		{
			modalVisual.gameObject.SetActive(scoreboardActive);
			background.SetActive(scoreboardActive);
			for (int i = 0; i < disableWhenActive.Length; i++)
			{
				disableWhenActive[i].SetActive(!scoreboardActive);
			}
			if (scoreboardActive)
			{
				camera.cullingMask &= ~cameraDisableLayersWhenActive.value;
			}
			else
			{
				camera.cullingMask |= cameraDisableLayersWhenActive.value;
			}
		}

		private void InputScoreboard(InputAction.CallbackContext context)
		{
			ScoreboardActive = context.ReadValueAsButton();
		}

		// Phase enter: groups by best row score, rows sorted, separators between groups; a combat phase starts with no
		// summaries.
		private void SortAndClearCombat()
		{
			sortWinState = GameState.winPhase.CheckWin();
			rowGroups.Sort(groupComparison);
			for (int i = 0; i < rowGroups.Count; i++)
			{
				rowGroups[i].transform.SetSiblingIndex(2 * i);
				rowGroups[i].Sort(islandScore);
				if (i < rowGroupSeparators.Count)
				{
					rowGroupSeparators[i].transform.SetSiblingIndex(2 * i + 1);
				}
			}
			if (GameState.TurnPhase is CombatPhase)
			{
				ClearCombatSummaries();
			}
		}

		private int CompareGroups(ScoreboardRowGroup a, ScoreboardRowGroup b)
		{
			return ScoreGroup(b) - ScoreGroup(a);
		}

		private int ScoreGroup(ScoreboardRowGroup group)
		{
			List<ScoreboardRow> rows = group.RowList;
			int best = int.MinValue;
			for (int i = 0; i < rows.Count; i++)
			{
				best = Math.Max(best, Score(rows[i].Island));
			}
			return best;
		}

		private int Score(Island island)
		{
			if (sortWinState.HasValue)
			{
				Player winner = sortWinState.GetValueOrDefault().winner;
				if (winner != null && winner == island.Owner)
				{
					return 1000;
				}
			}
			if (island.Owner.IsDefeated)
			{
				return -1;
			}
			return island.grid.Population;
		}
	}
}
