using System;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Meta
{
	[Serializable]
	public class InputSettings : SettingSet
	{
		[Serializable]
		public class InputSetting : Setting<InputSetting.Path>
		{
			[Serializable]
			public struct Path
			{
				public string value;

				public override string ToString()
				{
					return InputControlPath.ToHumanReadableString(value, out _, out _,
						InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames);
				}
			}

			[SerializeField]
			private InputActionReference actionReference;

			// Binding name inside the action ("" = the plain, non-composite binding).
			[SerializeField]
			private string compositePart;

			private Predicate<InputBinding> isCompositePart;

			public InputSetting()
				: base((Action<Path>)null)
			{
				apply = ApplyPath;
			}

			// Overrides the binding's path; an empty path removes the override (back to the asset's binding).
			private void ApplyPath(Path path)
			{
				Debug.Assert(actionReference != null);
				Debug.Assert(compositePart != null);
				InputAction action = actionReference.action;
				int bindingIndex = action.bindings.IndexOf(isCompositePart ??= IsCompositePart);
				if (bindingIndex < 0)
					throw new ArgumentException("No such composite part `" + compositePart + "` for action `" + action.name + "`.");
				if (path.value.Length < 1)
					action.RemoveBindingOverride(bindingIndex);
				else
					action.ApplyBindingOverride(bindingIndex, path.value);
			}

			private bool IsCompositePart(InputBinding binding)
			{
				return binding.name == compositePart;
			}
		}

		[InspectorName("move-up")]
		[UsedImplicitly]
		[Header("camera")]
		public InputSetting moveUp;

		[InspectorName("move-left")]
		[UsedImplicitly]
		public InputSetting moveLeft;

		[UsedImplicitly]
		[InspectorName("move-down")]
		public InputSetting moveDown;

		[InspectorName("move-right")]
		[UsedImplicitly]
		public InputSetting moveRight;

		[InspectorName("grab")]
		[UsedImplicitly]
		public InputSetting grab;

		[UsedImplicitly]
		[InspectorName("rotate")]
		[Header("building")]
		public InputSetting rotate;

		[UsedImplicitly]
		[InspectorName("mirror")]
		public InputSetting mirror;

		[UsedImplicitly]
		[InspectorName("keep-placing")]
		public InputSetting keepPlacing;

		[InspectorName("cancel")]
		[UsedImplicitly]
		public InputSetting cancel;

		[InspectorName("scoreboard")]
		[UsedImplicitly]
		[Header("interface")]
		public InputSetting scoreboard;
	}
}
