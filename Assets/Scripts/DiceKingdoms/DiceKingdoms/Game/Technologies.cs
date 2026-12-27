using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "Technologies", menuName = "Dice-Kingdoms/Technologies", order = 0)]
	public class Technologies : ScriptableObject
	{
		public AddRollTechnology additionalRoll;

		public DoubleCleanTileTechnology doubleCleanTile;

		public ReplaceBuildings upgradeGuardTower;

		public ReplaceSoldiers templars;

		public ReplaceSoldiers warlocks;

		public UnlockBuildingTechnology unlockStorage;

		public UnlockBuildingTechnology unlockLumberCamp;

		public UnlockBuildingTechnology unlockStoneQuarry;

		public UnlockBuildingTechnology unlockGuardTower;

		public UnlockBuildingTechnology unlockSorcererTower;

		public UnlockBuildingTechnology unlockHospital;

		public UnlockBuildingTechnology unlockMarket;

		public UnlockBuildingTechnology unlockCathedral;

		public UnlockBuildingTechnology unlockWindmill;

		public UnlockBuildingTechnology unlockArcheryRange;

		public UnlockBuildingTechnology unlockWonder;

		public UnlockBuildingTechnology unlockFishingShip;

		public UnlockBuildingTechnology unlockLighthouse;

		public UnlockBuildingTechnology unlockLandCamp;

		public RitualsTechnology rituals;

		public ShipCapacityTechnology shipHoldOptimization;

		public TradeEfficiencyTechnology tradeEfficiency;

		[Header("References")]
		[SerializeField]
		private TechTree[] techTrees;

		private Dictionary<TechnologyName, Technology> valuesByName;

		public Technology[] Values { get; private set; }

		// The order of Values is the network index of each technology (TechnologySerialization).
		private void Init()
		{
			Values = new Technology[]
			{
				additionalRoll,
				doubleCleanTile,
				upgradeGuardTower,
				templars,
				warlocks,
				rituals,
				shipHoldOptimization,
				tradeEfficiency,
				unlockStorage,
				unlockLumberCamp,
				unlockStoneQuarry,
				unlockGuardTower,
				unlockSorcererTower,
				unlockHospital,
				unlockMarket,
				unlockCathedral,
				unlockWindmill,
				unlockArcheryRange,
				unlockWonder,
				unlockFishingShip,
				unlockLighthouse,
				unlockLandCamp
			};
			valuesByName = new Dictionary<TechnologyName, Technology>(Values.Length);
			foreach (Technology technology in Values)
			{
				// Add (not indexer) so a duplicate name throws like the original ToDictionary.
				valuesByName.Add(technology.name, technology);
			}
		}

		private void OnEnable()
		{
			Init();
		}

		public Technology Get(TechnologyName name)
		{
			if (valuesByName == null)
			{
				Init();
			}
			if (valuesByName.TryGetValue(name, out Technology technology))
			{
				return technology;
			}
			throw new System.ArgumentException(string.Format("Missing technology {0}.", name));
		}

		// First tree of that civilization (original: Enumerable.First, throws when there is none).
		public TechTree TechTree(Civilization civilization)
		{
			// Built-in mods: a mod civilization's tree / a replaced built-in tree (lock-step, decided per match). No-op without them.
			if (DiceKingdoms.Mods.ModCivilizations.TryGetTechTree(this, civilization, out TechTree modTree))
			{
				return modTree;
			}
			for (int i = 0; i < techTrees.Length; i++)
			{
				if (techTrees[i].Civilization == civilization)
				{
					return techTrees[i];
				}
			}
			throw new System.InvalidOperationException("Sequence contains no matching element");
		}
	}
}
