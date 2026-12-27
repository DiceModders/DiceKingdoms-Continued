using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Meta
{
	/// <summary>Slider for a float setting; the setting's Range (when set) becomes the slider's bounds, label "F0".</summary>
	public class SettingInterfaceFloat : SettingInterface<float>
	{
		[SerializeField]
		private Slider slider;

		[SerializeField]
		private Label label;

		public override bool Interactable
		{
			set
			{
				slider.interactable = value;
			}
		}

		protected void Awake()
		{
			slider.onValueChanged.AddListener(OnSliderChange);
		}

		// Bounds first, then the value (same order as the original: a bound change may clamp and notify).
		protected override void SetValue(float value)
		{
			SettingSet.Range<float>? range = setting.Range;
			if (range.HasValue)
			{
				slider.minValue = range.Value.Min;
				slider.maxValue = range.Value.Max;
			}
			slider.value = value;
			label.SetText(new StructuredText($"{value.ToString("F0")}"));
		}

		private void OnSliderChange(float value)
		{
			setting.Value = value;
		}
	}
}
