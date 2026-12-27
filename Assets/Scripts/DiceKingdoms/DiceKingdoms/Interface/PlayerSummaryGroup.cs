using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// One team colour's block of player summaries (all players in one group outside team mode).
	public class PlayerSummaryGroup : MonoBehaviour
	{
		private readonly List<PlayerSummary> playerSummaries = new List<PlayerSummary>();

		public Team team;

		// Rebuild: cached comparison target (Sort runs at every phase enter).
		private Func<Island, int> sortScore;

		private Comparison<PlayerSummary> comparison;

		public IEnumerable<PlayerSummary> PlayerSummaries => playerSummaries;

		public void Add(PlayerSummary playerSummary)
		{
			playerSummary.transform.SetParent(transform, false);
			playerSummaries.Add(playerSummary);
			gameObject.SetActive(true);
		}

		public void Clear()
		{
			playerSummaries.Clear();
			gameObject.SetActive(false);
		}

		// Highest score first, sibling order follows.
		public void Sort(Func<Island, int> score)
		{
			sortScore = score;
			comparison ??= Compare;
			playerSummaries.Sort(comparison);
			for (int i = 0; i < playerSummaries.Count; i++)
			{
				playerSummaries[i].transform.SetSiblingIndex(i);
			}
		}

		private int Compare(PlayerSummary a, PlayerSummary b)
		{
			return sortScore(b.Island) - sortScore(a.Island);
		}
	}
}
