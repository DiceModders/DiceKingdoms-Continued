using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Sprite per resource, indexed by the Resource value.
	[CreateAssetMenu(fileName = "ResourceIcons", menuName = "Dice-Kingdoms/ResourceIcons", order = 0)]
	public class ResourceIcons : ScriptableObject
	{
		[SerializeField]
		private Sprite[] icons;

		public Sprite this[Resource resource] => icons[(int)resource];
	}
}
