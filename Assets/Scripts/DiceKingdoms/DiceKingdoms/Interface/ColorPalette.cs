using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	[CreateAssetMenu(fileName = "ColorPalette", menuName = "Dice-Kingdoms/ColorPalette", order = 1)]
	public class ColorPalette : ScriptableObject
	{
		[SerializeField]
		private Texture2D texture;

		[SerializeField]
		private int2 playerColorPosition;

		public Texture2D Texture => texture;

		public int2 PlayerColorPosition => playerColorPosition;

		public Color this[int2 position] => texture.GetPixel(position.x, position.y);

		// Fixed palette cells.
		public Color GainColor => texture.GetPixel(1, 2);

		public Color LossColor => texture.GetPixel(1, 6);

		public Color InformationBlueColor => texture.GetPixel(2, 5);
	}
}
