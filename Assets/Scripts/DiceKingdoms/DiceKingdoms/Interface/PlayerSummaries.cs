using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// HUD list of the players: 12 pooled summaries and one group per team colour. Filled at match start (islands order,
	// group = first one, or the owner's team in team mode), cleared on reset, re-sorted at every phase enter
	// (winner first, then by population, defeated last; groups by their best summary).
	public class PlayerSummaries : MonoBehaviour
	{
		private const int SUMMARY_COUNT = 12;

		[Header("References")]
		[SerializeField]
		private PlayerColors playerColors;

		[SerializeField]
		private PlayerSummaryGroup playerSummaryGroupPrefab;

		[SerializeField]
		private PlayerSummary playerSummaryPrefab;

		[SerializeField]
		private Transform holder;

		private readonly List<PlayerSummary> playerSummaries = new List<PlayerSummary>();

		private readonly List<PlayerSummaryGroup> playerSummaryGroups = new List<PlayerSummaryGroup>();

		// Rebuild: cached delegates and the win state used by the current sort.
		private GameState gameState;

		private WinPhase.WinState? sortWinState;

		private Comparison<PlayerSummaryGroup> groupComparison;

		private Func<Island, int> islandScore;

		private Action onStartGame;

		private Action onReset;

		private Action onEnterPhase;

		public void Awake()
		{
			gameState = FindObjectOfType<GameState>();
			for (int i = 0; i < SUMMARY_COUNT; i++)
			{
				PlayerSummary summary = Instantiate(playerSummaryPrefab, holder);
				summary.gameObject.SetActive(false);
				playerSummaries.Add(summary);
			}
			Team[] teams = playerColors.Teams;
			for (int i = 0; i < teams.Length; i++)
			{
				PlayerSummaryGroup group = Instantiate(playerSummaryGroupPrefab, holder);
				group.team = teams[i];
				group.gameObject.SetActive(false);
				playerSummaryGroups.Add(group);
			}
			groupComparison = CompareGroups;
			islandScore = Score;
			onStartGame = Populate;
			onReset = ResetSummaries;
			onEnterPhase = Sort;
			if (gameState != null)
			{
				gameState.onStartGame += onStartGame;
				gameState.onReset += onReset;
				gameState.onEnterPhase += onEnterPhase;
			}
		}

		protected void OnDestroy()
		{
			if (gameState != null)
			{
				gameState.onStartGame -= onStartGame;
				gameState.onReset -= onReset;
				gameState.onEnterPhase -= onEnterPhase;
			}
		}

		// Rebuild: null when the player has no summary (the original First() threw).
		public PlayerSummary Summary(Player player)
		{
			for (int i = 0; i < playerSummaries.Count; i++)
			{
				Island island = playerSummaries[i].Island;
				if (island != null && island.Owner == player)
				{
					return playerSummaries[i];
				}
			}
			return null;
		}

		private void ResetSummaries()
		{
			for (int i = 0; i < playerSummaryGroups.Count; i++)
			{
				playerSummaryGroups[i].Clear();
			}
			for (int i = 0; i < playerSummaries.Count; i++)
			{
				PlayerSummary summary = playerSummaries[i];
				summary.Clear();
				summary.transform.SetParent(holder, false);
				summary.gameObject.SetActive(false);
			}
		}

		private void Populate()
		{
			ResetSummaries();
			bool teams = gameState.LobbySettings.Teams;
			GameState.IslandCollection islands = gameState.islands;
			for (int i = 0; i < islands.Count; i++)
			{
				Island island = islands[i];
				PlayerSummary summary = playerSummaries[i];
				summary.SetIsland(island);
				PlayerSummaryGroup group = null;
				for (int g = 0; g < playerSummaryGroups.Count; g++)
				{
					if (!teams || playerSummaryGroups[g].team == island.Owner.Team)
					{
						group = playerSummaryGroups[g];
						break;
					}
				}
				group.Add(summary);
				summary.gameObject.SetActive(true);
			}
		}

		private void Sort()
		{
			sortWinState = gameState.winPhase.CheckWin();
			playerSummaryGroups.Sort(groupComparison);
			for (int i = 0; i < playerSummaryGroups.Count; i++)
			{
				PlayerSummaryGroup group = playerSummaryGroups[i];
				group.transform.SetSiblingIndex(i);
				group.Sort(islandScore);
			}
		}

		private int CompareGroups(PlayerSummaryGroup a, PlayerSummaryGroup b)
		{
			return ScoreGroup(b) - ScoreGroup(a);
		}

		// Best summary score of the group, -3 when empty.
		private int ScoreGroup(PlayerSummaryGroup group)
		{
			int best = -3;
			bool any = false;
			foreach (PlayerSummary summary in group.PlayerSummaries)
			{
				int score = Score(summary.Island);
				if (!any || score > best)
				{
					best = score;
					any = true;
				}
			}
			return best;
		}

		// 1000 for the current winner, -1 defeated, else the island's population; -2 without an island.
		private int Score(Island island)
		{
			if (island == null)
			{
				return -2;
			}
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
