using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "BuildingTints", menuName = "Dice-Kingdoms/BuildingTints", order = 0)]
	public class BuildingTints : ScriptableObject
	{
		public ColoredPaperUtils.TintColors hungryTint;

		public ColoredPaperUtils.TintColors deathInCombatTint;

		public ColoredPaperUtils.TintColors sickTint;

		public ColoredPaperUtils.TintColors burntTint;
	}
}
