using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// One producer type in the harvest screen's producer bar: icon, "×count" and a tooltip with the yield.
	public class HarvestProducerIcon : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Image icon;

		[SerializeField]
		private Label countLabel;

		[SerializeField]
		private HasToolTip hasToolTip;

		// Rebuild: the label is re-rendered only when the count changes.
		private int? shownCount;

		public Sprite Icon
		{
			set
			{
				icon.sprite = value;
			}
		}

		public int Count
		{
			set
			{
				if (shownCount == value)
				{
					return;
				}
				shownCount = value;
				countLabel.SetText(new StructuredText($"×{value}"));
			}
		}

		public StructuredText ToolTip
		{
			set
			{
				hasToolTip.text = value;
			}
		}
	}
}
