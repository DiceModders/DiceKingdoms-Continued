using System;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public abstract class Technology
	{
		public TechnologyName name;

		public ResourceAmount cost;

		public abstract Sprite Icon(PlayerSkins skins, PlayerColor color);

		public override string ToString()
		{
			return name.ToString();
		}

		public abstract void OnLearn(Island island);
	}
}
