using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[RequireComponent(typeof(Island))]
	public class TestCombat : MonoBehaviour
	{
		public BuildingTypes buildingTypes;

		public PlayerColors playerColors;

		public SkinRegistry skinRegistry;

		public Player defender;

		public Player attacker;

		public float timeScale;

		public float startDelay;

		public int unitCountFactor;

		public Unit.Type attackUnit;

		public Unit.Type defenseUnit;

		public Civilization attackCivilization;

		public Civilization defenseCivilization;

		public int attackColor;

		public int defenseColor;

		private Island island;

		private CombatGrid combatGrid;

		protected void Awake()
		{
		}

		protected void Start()
		{
		}

		private void TestPseudoRandom()
		{
		}

		protected void Update()
		{
		}
	}
}
