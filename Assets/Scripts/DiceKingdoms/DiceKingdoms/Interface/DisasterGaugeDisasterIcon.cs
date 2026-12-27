using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// One disaster marker on the disaster gauge: icon, selected background (the disaster that will strike), tooltip /
	// description text on the left or right side, and a "×n" multiplier (multi-meteor).
	public class DisasterGaugeDisasterIcon : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Image disasterImage;

		[SerializeField]
		private Image backgroundImage;

		[SerializeField]
		private Sprite unSelectedBackgroundSprite;

		[SerializeField]
		private Sprite selectedBackgroundSprite;

		[SerializeField]
		private HasToolTip toolTip;

		[SerializeField]
		private Label[] descriptionLabels;

		[SerializeField]
		private GameObject leftDescription;

		[SerializeField]
		private GameObject rightDescription;

		[SerializeField]
		private Label multiplier;

		// Rebuild: the multiplier label is re-rendered only when the value changes.
		private int? shownMultiplier;

		public Sprite Icon
		{
			set
			{
				disasterImage.sprite = value;
			}
		}

		public bool Selected
		{
			set
			{
				backgroundImage.sprite = value ? selectedBackgroundSprite : unSelectedBackgroundSprite;
			}
		}

		public StructuredText Text
		{
			set
			{
				toolTip.text = value;
				for (int i = 0; i < descriptionLabels.Length; i++)
				{
					descriptionLabels[i].SetText(value);
				}
			}
		}

		// Negative: description on the left, positive: on the right.
		public int SideSign
		{
			set
			{
				if (leftDescription != null)
				{
					leftDescription.SetActive(value < 0);
				}
				if (rightDescription != null)
				{
					rightDescription.SetActive(value > 0);
				}
			}
		}

		public int Multiplier
		{
			set
			{
				if (multiplier == null)
				{
					return;
				}
				multiplier.gameObject.SetActive(value > 1);
				if (shownMultiplier == value)
				{
					return;
				}
				shownMultiplier = value;
				multiplier.SetText(new StructuredText($"×{value}"));
			}
		}
	}
}
