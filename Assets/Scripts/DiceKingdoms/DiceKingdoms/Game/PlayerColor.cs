using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	public class PlayerColor
	{
		// Copy of the palette texture with the player-color pixel set to Color.
		public Texture2D CustomColorPalette { get; }

		public int Index { get; }

		public string Name { get; }

		public int2 PaletteColor { get; }

		public Color Color { get; }

		public Sprite PennantSprite { get; }

		public Team Team { get; set; }

		public PlayerColor(int index, string name, int2 paletteColor, ColorPalette palette, Sprite pennantSprite)
		{
			Index = index;
			Name = name;
			PennantSprite = pennantSprite;
			PaletteColor = paletteColor;
			Color = palette[paletteColor];

			Texture2D source = palette.Texture;
			Texture2D texture = new Texture2D(source.width, source.height, source.format, source.mipmapCount, false)
			{
				filterMode = source.filterMode
			};
			Graphics.CopyTexture(source, texture);
			int2 position = palette.PlayerColorPosition;
			texture.SetPixel(position.x, position.y, Color);
			texture.Apply();
			CustomColorPalette = texture;
		}

		public override string ToString()
		{
			return Name;
		}
	}
}
