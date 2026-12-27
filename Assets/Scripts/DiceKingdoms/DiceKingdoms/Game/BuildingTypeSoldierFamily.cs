using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class BuildingTypeSoldierFamily : BuildingType
	{
		[Header("References")]
		[SerializeField]
		private Unit.Family soldierFamily;

		public Unit.Family SoldierFamily => soldierFamily;
	}
}
