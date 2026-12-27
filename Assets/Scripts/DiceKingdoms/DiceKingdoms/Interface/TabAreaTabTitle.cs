using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Tab title image swapping between the selected and unselected sprite.</summary>
	public class TabAreaTabTitle : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Image image;

		[SerializeField]
		private Sprite selectedSprite;

		[SerializeField]
		private Sprite unselectedSprite;

		public bool Selected
		{
			set
			{
				image.sprite = value ? selectedSprite : unselectedSprite;
			}
		}
	}
}
