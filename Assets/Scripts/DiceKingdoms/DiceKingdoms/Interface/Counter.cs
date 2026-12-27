using System;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Number label that counts towards TargetValue (speed = minSpeed + distance * proportionalSpeed per second).
	/// Hidden while TargetValue is null. Updates only while counting.
	/// </summary>
	public class Counter : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Label label;

		[Header("Constants")]
		[SerializeField]
		private float minSpeed;

		[SerializeField]
		private float proportionalSpeed;

		private int? targetValue;

		private float value;

		public Func<int, StructuredText> render = RenderDefault;

		public Color Color
		{
			get
			{
				return label.Color;
			}
			set
			{
				label.Color = value;
			}
		}

		/// <summary>Showing a hidden counter restarts it from 0.</summary>
		public int? TargetValue
		{
			get
			{
				return targetValue;
			}
			set
			{
				if (!targetValue.HasValue && value.HasValue)
				{
					this.value = 0f;
					label.SetText(render(0));
				}
				targetValue = value;
				label.gameObject.SetActive(value.HasValue);
				enabled = value.HasValue && value.Value != this.value;
			}
		}

		public int Value => (int)Mathf.Round(value);

		private static StructuredText RenderDefault(int v)
		{
			return new StructuredText($"{v}");
		}

		protected void Awake()
		{
			// Starts shown at 0 (the original rendered 0 twice here).
			TargetValue = 0;
		}

		protected void Update()
		{
			if (!targetValue.HasValue)
			{
				enabled = false;
				return;
			}
			float target = targetValue.Value;
			int previous = (int)Mathf.Round(value);
			float distance = target - value;
			float step = Time.deltaTime * (Mathf.Abs(distance) * proportionalSpeed + minSpeed);
			value = step < Mathf.Abs(distance) ? value + (distance >= 0f ? step : -step) : target;
			int shown = (int)Mathf.Round(value);
			if (shown != previous)
				label.SetText(render(shown));
			if (value == target)
				enabled = false;
		}
	}
}
