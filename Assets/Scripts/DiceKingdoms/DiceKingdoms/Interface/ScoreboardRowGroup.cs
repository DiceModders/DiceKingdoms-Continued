using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Rows of one team (all players outside team mode).
	public class ScoreboardRowGroup : MonoBehaviour
	{
		private readonly List<ScoreboardRow> rows = new List<ScoreboardRow>();

		// Rebuild: cached comparison target.
		private Func<Island, int> sortScore;

		private Comparison<ScoreboardRow> comparison;

		public IEnumerable<ScoreboardRow> Rows => rows;

		internal List<ScoreboardRow> RowList => rows;

		public void Add(ScoreboardRow row)
		{
			rows.Add(row);
		}

		// Highest score first, sibling order follows.
		public void Sort(Func<Island, int> score)
		{
			sortScore = score;
			comparison ??= Compare;
			rows.Sort(comparison);
			for (int i = 0; i < rows.Count; i++)
			{
				rows[i].transform.SetSiblingIndex(i);
			}
		}

		private int Compare(ScoreboardRow a, ScoreboardRow b)
		{
			return sortScore(b.Island) - sortScore(a.Island);
		}
	}
}
