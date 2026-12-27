using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Utility.Input
{
	public static class InputSystemUtils
	{
		/// <summary>Subscribes to started, performed and canceled.</summary>
		public static void AddCallback(this InputAction action, Action<InputAction.CallbackContext> callback)
		{
			action.started += callback;
			action.performed += callback;
			action.canceled += callback;
		}

		public static void RemoveCallback(this InputAction action, Action<InputAction.CallbackContext> callback)
		{
			action.started -= callback;
			action.performed -= callback;
			action.canceled -= callback;
		}

		// The original's Input System returned the platform's scroll range (Windows: 120 per notch) and the camera
		// zoom constants are tuned for it; newer Input System versions normalise to 1 per notch by default.
		// The UI module divides by InputSystem.scrollWheelDeltaPerTick, so UI scrolling is the same either way.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void UsePlatformScrollRange()
		{
			InputSystem.settings.scrollDeltaBehavior = InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange;
		}
	}
}
