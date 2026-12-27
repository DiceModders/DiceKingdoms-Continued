using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	public static class AvailableActionsUtils
	{
		// Key hint entry: the action's first binding and the text "available-action.<descriptionKey>".
		public static AvailableActions.Action AvailableAction(this InputActionReference actionReference, string descriptionKey)
		{
			return new AvailableActions.Action { actionReference = actionReference, descriptionKey = descriptionKey };
		}
	}
}
