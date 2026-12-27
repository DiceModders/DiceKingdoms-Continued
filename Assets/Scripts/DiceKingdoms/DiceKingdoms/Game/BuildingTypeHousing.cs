using System;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class BuildingTypeHousing : BuildingType
	{
		public ResourceAmount[] possibleYields;

		public Color diceColor;

		public Unit.Type unitType;

		[HideInInspector]
		public Dice dicePrefab;
	}
}
