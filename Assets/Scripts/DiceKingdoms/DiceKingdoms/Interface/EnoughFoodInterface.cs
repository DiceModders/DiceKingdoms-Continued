using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Harvest screen sign comparing the food after harvest (clamped to capacity) with the food upkeep (population):
	// "<" loss colour, "=" neutral, ">" gain colour.
	public class EnoughFoodInterface : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private ColorPalette colorPalette;

		[SerializeField]
		private Label label;

		private Color colorLess;

		private Color colorEqual;

		private Color colorMore;

		private static readonly StructuredText LESS = new StructuredText($"<");

		private static readonly StructuredText EQUAL = new StructuredText($"=");

		private static readonly StructuredText MORE = new StructuredText($">");

		// Rebuild: last shown sign (-1, 0, 1); the label is only touched when it changes.
		private int? shownSign;

		public int FoodSurplus
		{
			set
			{
				int sign = value < 0 ? -1 : value == 0 ? 0 : 1;
				if (shownSign == sign)
				{
					return;
				}
				shownSign = sign;
				label.Color = sign < 0 ? colorLess : sign == 0 ? colorEqual : colorMore;
				label.SetText(sign < 0 ? LESS : sign == 0 ? EQUAL : MORE);
			}
		}

		protected void Awake()
		{
			Texture2D texture = colorPalette.Texture;
			colorLess = texture.GetPixel(1, 6);
			colorEqual = texture.GetPixel(2, 0);
			colorMore = texture.GetPixel(1, 2);
		}
	}
}
