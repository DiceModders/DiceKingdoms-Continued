using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Button with an icon image; the icon is tinted with disabledFilter while disabled, white otherwise.</summary>
	public class ButtonIcon : BaseButton
	{
		[SerializeField]
		private Image image;

		[SerializeField]
		private Color disabledFilter;

		public Sprite Icon
		{
			get
			{
				return image.sprite;
			}
			set
			{
				image.sprite = value;
			}
		}

		protected override void Awake()
		{
			base.Awake();
			onStateChange += ApplyStateColor;
		}

		private void ApplyStateColor(State _, State newState)
		{
			image.color = newState == State.DISABLED ? disabledFilter : Color.white;
		}
	}
}
