using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public abstract class IconTechnology : Technology
	{
		[SerializeField]
		private Sprite icon;

		public override Sprite Icon(PlayerSkins skins, PlayerColor color)
		{
			return icon;
		}
	}
}
