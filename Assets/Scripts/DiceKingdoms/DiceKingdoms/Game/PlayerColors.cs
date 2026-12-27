using System;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "PlayerColors", menuName = "Dice-Kingdoms/PlayerColors", order = 2)]
	public class PlayerColors : ScriptableObject
	{
		[Serializable]
		public struct PlayerColorSpec
		{
			public string name;

			public int2 paletteColor;

			public Sprite pennantSprite;
		}

		[SerializeField]
		public int colorsPerTeam;

		[SerializeField]
		private PlayerColorSpec[] colorSpecs;

		[SerializeField]
		private ColorPalette colorPalette;

		// Team i = Colors[i * colorsPerTeam .. (i + 1) * colorsPerTeam).
		public Team[] Teams { get; private set; }

		// Index on the wire = position in colorSpecs.
		public PlayerColor[] Colors { get; private set; }

		public void Init()
		{
			PlayerColor[] colors = new PlayerColor[colorSpecs.Length];
			for (int i = 0; i < colors.Length; i++)
			{
				PlayerColorSpec spec = colorSpecs[i];
				colors[i] = new PlayerColor(i, spec.name, spec.paletteColor, colorPalette, spec.pennantSprite);
			}
			Colors = colors;

			Team[] teams = new Team[colors.Length / colorsPerTeam];
			for (int i = 0; i < teams.Length; i++)
				teams[i] = new Team(i, colors[(i * colorsPerTeam)..((i + 1) * colorsPerTeam)]);
			Teams = teams;
		}

		private void OnEnable()
		{
			Init();
		}
	}
}
