using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>Button with a text label; the label colour is multiplied by disabledFilter while disabled.</summary>
	public class ButtonLabel : BaseButton
	{
		public Label label;

		[SerializeField]
		private Color disabledFilter;

		private Color baseColor;

		protected override void Awake()
		{
			base.Awake();
			baseColor = label.Color;
			onStateChange += ApplyStateColor;
		}

		private void ApplyStateColor(State _, State newState)
		{
			label.Color = newState == State.DISABLED ? baseColor * disabledFilter : baseColor;
		}
	}
}
