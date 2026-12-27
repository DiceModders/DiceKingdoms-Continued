using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Hint bar of the keys usable right now (rotate, mirror, cancel...): one pooled row per available action.
	public class AvailableActions : MonoBehaviour
	{
		public class Action
		{
			public InputActionReference actionReference;

			public string descriptionKey;
		}

		[SerializeField]
		private RectTransform actionsHolder;

		[SerializeField]
		private AvailableAction availableActionPrefab;

		// Rebuild: the original moved the bar out of the Training panel's way (holderTrainingPosition); Training is removed.
		private readonly Dictionary<Action, AvailableAction> availableActions = new Dictionary<Action, AvailableAction>();

		public void Available(Action action)
		{
			if (availableActions.ContainsKey(action))
			{
				return;
			}
			AvailableAction row = Pool.Allocate(availableActionPrefab, actionsHolder);
			InputBinding binding = action.actionReference.action.bindings[0];
			string key = InputControlPath.ToHumanReadableString(binding.effectivePath, out _, out _,
				InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames);
			key = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key);
			row.keyLabel.SetText(new StructuredText($"{key}"));
			ITextElement description = ITextElement.L("available-action." + action.descriptionKey);
			row.actionLabel.SetText(new StructuredText($"{description}"));
			availableActions[action] = row;
		}

		public void Unavailable(Action action)
		{
			if (!availableActions.TryGetValue(action, out AvailableAction row))
			{
				return;
			}
			Pool.Free(row);
			availableActions.Remove(action);
		}
	}
}
