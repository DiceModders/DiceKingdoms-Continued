using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "BuildingTypes", menuName = "Dice-Kingdoms/BuildingTypes", order = 0)]
	public class BuildingTypes : ScriptableObject
	{
		[Header("T1")]
		public BuildingTypeCastle castle;

		public BuildingType wall;

		public BuildingTypeProducerFixed farm;

		public BuildingTypeHousing cottage;

		public BuildingTypeHousing church;

		public BuildingTypeHousing house;

		public BuildingTypeHousing barracks;

		public BuildingTypeDock dock;

		public BuildingTypeTech university;

		[Header("T2")]
		public BuildingType storage;

		public BuildingType guardTower;

		public BuildingType guardTowerUp;

		public BuildingTypeHousing sorcererTower;

		public BuildingTypeHospital hospital;

		public BuildingTypeProducerAmplifier cathedral;

		public BuildingTypeProducerAmplifier windmill;

		public BuildingTypeSoldierFamily archeryRange;

		public BuildingTypeProducerNature fishingShip;

		[Header("T3")]
		public BuildingTypeApplyModifierInRange lighthouse;

		public BuildingTypeProducerNature lumberCamp;

		public BuildingTypeProducerNature stoneQuarry;

		public BuildingType market;

		public BuildingTypeLandExtension landCamp;

		public BuildingTypeWonder wonder;

		[Header("Dices")]
		[SerializeField]
		private string dicePrefabsFolder;

		[SerializeField]
		private Dice baseDicePrefab;

		[SerializeField]
		private DiceFaceYields diceFaceYieldsPrefab;

		private Dictionary<BuildingTypeName, BuildingType> typesByName;

		public BuildingType[] Types { get; private set; }

		// Types order is the network index of a building type (BuildingSerialization) - do not reorder.
		private void Init()
		{
			Types = new BuildingType[]
			{
				archeryRange, barracks, castle, cathedral, church, cottage, dock, farm,
				guardTower, guardTowerUp, hospital, house, lumberCamp, market, sorcererTower, stoneQuarry,
				storage, university, wall, windmill, wonder, fishingShip, lighthouse, landCamp
			};
			// Built-in Casino 1.0.2: type 24 at the end, always (rule on or off), on every computer (CasinoType.InitPostfix), so the network
			// index of every type is the same as for an original player with the mod.
			Types = DiceKingdoms.Mods.CasinoType.Append(Types, market);
			typesByName = new Dictionary<BuildingTypeName, BuildingType>(Types.Length);
			foreach (BuildingType type in Types)
			{
				typesByName.Add(type.name, type);
			}
		}

		private void OnEnable()
		{
			Init();
		}

		public BuildingType Get(BuildingTypeName name)
		{
			if (typesByName == null)
			{
				Init();
			}
			if (typesByName.TryGetValue(name, out BuildingType type))
			{
				return type;
			}
			throw new System.ArgumentException(string.Format("Missing building type {0}.", name));
		}
	}
}
