using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Re-roll button decorations: shown only while the button is interactable.
	// Rebuild: follows BaseButton.onInteractableChange instead of copying the flag every frame.
	public class ReRollButton : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private BaseButton button;

		[SerializeField]
		private GameObject[] ornaments;

		private System.Action<bool> onInteractableChange;

		protected void OnEnable()
		{
			button.onInteractableChange += onInteractableChange ??= SetOrnaments;
			SetOrnaments(button.Interactable);
		}

		protected void OnDisable()
		{
			if (button != null)
			{
				button.onInteractableChange -= onInteractableChange;
			}
		}

		private void SetOrnaments(bool interactable)
		{
			for (int i = 0; i < ornaments.Length; i++)
			{
				ornaments[i].SetActive(interactable);
			}
		}
	}
}
