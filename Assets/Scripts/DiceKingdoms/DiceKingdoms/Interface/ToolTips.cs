using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Shows the hovered HasToolTip's text after `delay` seconds (unscaled) and keeps it at the mouse.
	/// Runs only while something is hovered; disables itself once the tooltip is hidden.
	/// </summary>
	public class ToolTips : MonoBehaviour
	{
		public float delay;

		public ToolTip toolTip;

		private HasToolTip current;

		private float? enterTime;

		protected void Update()
		{
			if (!enterTime.HasValue || Time.unscaledTime < enterTime.Value + delay)
			{
				toolTip.gameObject.SetActive(false);
				if (!enterTime.HasValue)
					enabled = false;
				return;
			}
			toolTip.gameObject.SetActive(true);
			Mouse mouse = Mouse.current;
			if (mouse == null)
				return;
			Vector2 position = mouse.position.ReadValue();
			toolTip.SetScreenPosition(new Unity.Mathematics.float2(Mathf.Round(position.x), Mathf.Round(position.y)));
		}

		// No text, nothing to show (the original threw while rendering null).
		public void Enter(HasToolTip @object)
		{
			if (@object.text == null)
				return;
			current = @object;
			enterTime = Time.unscaledTime;
			toolTip.Show(@object.text, @object.maxWidth);
			enabled = true;
		}

		public void Exit(HasToolTip @object)
		{
			if (@object != current)
				return;
			current = null;
			enterTime = null;
		}
	}
}
