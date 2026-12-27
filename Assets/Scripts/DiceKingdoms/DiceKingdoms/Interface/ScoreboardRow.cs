using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.Assertions;

namespace DiceKingdoms.Interface
{
	// One player's scoreboard row: name, then 10 cells (ping, the 7 resources FOOD..MILITARY, population, technologies)
	// cloned from firstStat.
	public class ScoreboardRow : MonoBehaviour
	{
		private const int STAT_COUNT = 10;

		private Island island;

		public Label kingdomLabel;

		public ScoreboardStat firstStat;

		private ScoreboardStat[] stats;

		public Island Island
		{
			get
			{
				return island;
			}
			set
			{
				Assert.IsNull(island);
				island = value;
				kingdomLabel.SetText(new StructuredText($"{island.Owner}"));
			}
		}

		protected void Start()
		{
			stats = new ScoreboardStat[STAT_COUNT];
			stats[0] = firstStat;
			Transform parent = firstStat.transform.parent;
			for (int i = 1; i < STAT_COUNT; i++)
			{
				stats[i] = Instantiate(firstStat, parent);
			}
			stats[0].InitPing(island);
			for (int r = 0; r < 7; r++)
			{
				stats[1 + r].InitResource(island, (Resource)r);
			}
			stats[8].InitPopulation(island);
			stats[9].InitTechnologies(island);
		}
	}
}
