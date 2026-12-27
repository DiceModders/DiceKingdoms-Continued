using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Scoreboard card of one attacker in a running combat: names, soldiers "initial ±delta", pillaged buildings and
	// inhabitants (icon×count, sorted), resource reward (frame hidden when nothing).
	public class ScoreboardCombatSummary : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Label attackerNameLabel;

		[SerializeField]
		private Label attackerSoldiersLabel;

		[SerializeField]
		private Label defenderNameLabel;

		[SerializeField]
		private Label defenderSoldiersLabel;

		[SerializeField]
		private Label pillagedLabel;

		[SerializeField]
		private Label rewardLabel;

		[SerializeField]
		private GameObject rewardFrame;

		[SerializeField]
		private ColorPalette colorPalette;

		private StatefulText<(int initial, int delta)> attackerSoldierStateful;

		private StatefulText<(int initial, int delta)> defenderSoldierStateful;

		private StatefulText<int> pillagedStateful;

		private StatefulText<ResourceAmount> rewardStateful;

		// Rebuild: reused count buffers for the pillage text.
		private readonly List<KeyValuePair<BuildingType, int>> buildingCounts = new List<KeyValuePair<BuildingType, int>>();

		private readonly List<KeyValuePair<Unit.Type, int>> inhabitantCounts = new List<KeyValuePair<Unit.Type, int>>();

		private bool? rewardShown;

		public Player Attacker { get; set; }

		public CombatGrid CombatGrid { get; set; }

		private Player Defender => CombatGrid.Island.Owner;

		protected void Start()
		{
			attackerNameLabel.SetText(new StructuredText($"{Attacker}"));
			defenderNameLabel.SetText(new StructuredText($"{Defender}"));
			attackerSoldierStateful = MakeSoldierStateful();
			attackerSoldierStateful.Bind(attackerSoldiersLabel);
			defenderSoldierStateful = MakeSoldierStateful();
			defenderSoldierStateful.Bind(defenderSoldiersLabel);
			pillagedStateful = new StatefulText<int>(0, RenderPillaged);
			pillagedStateful.Bind(pillagedLabel);
			rewardStateful = new StatefulText<ResourceAmount>(ResourceAmount.ZERO, reward => new StructuredText($"{reward}"));
			rewardStateful.Bind(rewardLabel);
		}

		private StatefulText<(int initial, int delta)> MakeSoldierStateful()
		{
			return new StatefulText<(int initial, int delta)>((0, 0), RenderSoldiers);
		}

		private StructuredText RenderSoldiers((int initial, int delta) state)
		{
			if (state.delta < 1)
			{
				if (state.delta == 0)
				{
					return new StructuredText($"{state.initial}");
				}
				return new StructuredText($"{state.initial} {colorPalette.LossColor}{state.delta}");
			}
			return new StructuredText($"{state.initial} {colorPalette.GainColor}+{state.delta}");
		}

		// Counts in first-seen order, then sorted by building name / unit type.
		private StructuredText RenderPillaged(int _)
		{
			StructuredText.Builder builder = new StructuredText.Builder();
			Player defender = Defender;
			Player attacker = Attacker;
			buildingCounts.Clear();
			IReadOnlyList<BuildingType> buildings = CombatGrid.PillagedBuildings(attacker);
			for (int i = 0; i < buildings.Count; i++)
			{
				Increment(buildingCounts, buildings[i]);
			}
			buildingCounts.Sort((a, b) => a.Key.name.CompareTo(b.Key.name));
			for (int i = 0; i < buildingCounts.Count; i++)
			{
				builder.Add($"{(buildingCounts[i].Key, defender)}×{buildingCounts[i].Value}");
			}
			inhabitantCounts.Clear();
			IReadOnlyList<Unit.Type> inhabitants = CombatGrid.PillagedInhabitants(attacker);
			for (int i = 0; i < inhabitants.Count; i++)
			{
				Increment(inhabitantCounts, inhabitants[i]);
			}
			inhabitantCounts.Sort((a, b) => a.Key.CompareTo(b.Key));
			for (int i = 0; i < inhabitantCounts.Count; i++)
			{
				builder.Add($"{(inhabitantCounts[i].Key, defender)}×{inhabitantCounts[i].Value}");
			}
			return builder.Build();
		}

		private static void Increment<T>(List<KeyValuePair<T, int>> counts, T key)
		{
			for (int i = 0; i < counts.Count; i++)
			{
				if (EqualityComparer<T>.Default.Equals(counts[i].Key, key))
				{
					counts[i] = new KeyValuePair<T, int>(key, counts[i].Value + 1);
					return;
				}
			}
			counts.Add(new KeyValuePair<T, int>(key, 1));
		}

		protected void Update()
		{
			CombatGrid grid = CombatGrid;
			Player attacker = Attacker;
			attackerSoldierStateful.State = (grid.SoldiersInitial(attacker), grid.SoldiersDelta(attacker));
			Player defender = Defender;
			defenderSoldierStateful.State = (grid.SoldiersInitial(defender), grid.SoldiersDelta(defender));
			pillagedStateful.State = grid.PillagedBuildings(attacker).Count + grid.PillagedInhabitants(attacker).Count;
			ResourceAmount reward = grid.PillagedResources(attacker);
			rewardStateful.State = reward;
			bool show = reward.Total > 0;
			if (rewardShown != show)
			{
				rewardShown = show;
				rewardFrame.SetActive(show);
			}
		}
	}
}
