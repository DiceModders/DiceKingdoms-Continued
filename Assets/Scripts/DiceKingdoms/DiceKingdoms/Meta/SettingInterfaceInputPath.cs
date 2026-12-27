using System;
using System.Globalization;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Key binding row: shows the path as a short title-cased name; clicking the key starts a capture (label
	/// blank), the next button press from the keyboard becomes the new path, any other device just ends it.
	/// Clicking again while capturing cancels.
	/// </summary>
	public class SettingInterfaceInputPath : SettingInterface<InputSettings.InputSetting.Path>, IPointerClickHandler, IEventSystemHandler
	{
		[SerializeField]
		private Label keyLabel;

		[SerializeField]
		private RectTransform key;

		private IDisposable capturing;

		private bool interactable;

		private Action<InputControl> onAnyButtonPress;

		private const InputControlPath.HumanReadableStringOptions KEY_NAME_OPTIONS =
			InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames;

		private bool Capturing => capturing != null;

		public override bool Interactable
		{
			set
			{
				interactable = value;
			}
		}

		protected override void SetValue(InputSettings.InputSetting.Path value)
		{
			string keyName = InputControlPath.ToHumanReadableString(value.value, out _, out _, KEY_NAME_OPTIONS);
			keyLabel.SetText(new StructuredText($"{CultureInfo.InvariantCulture.TextInfo.ToTitleCase(keyName)}"));
		}

		public void OnPointerClick(PointerEventData eventData)
		{
			if (!interactable)
				return;
			if (Capturing)
			{
				StopCapture();
				return;
			}
			if (eventData.hovered.Contains(key.gameObject))
				StartCapture();
		}

		private void StartCapture()
		{
			keyLabel.SetText(StructuredText.EMPTY);
			capturing = UnityEngine.InputSystem.Utilities.Observable.Call(UnityEngine.InputSystem.InputSystem.onAnyButtonPress, onAnyButtonPress ??= OnAnyButtonPress);
		}

		private void StopCapture()
		{
			SetValue(setting.Value);
			capturing?.Dispose();
			capturing = null;
		}

		private void OnAnyButtonPress(InputControl control)
		{
			if (control.device == Keyboard.current)
				setting.Value = new InputSettings.InputSetting.Path { value = control.path };
			StopCapture();
		}
	}
}
