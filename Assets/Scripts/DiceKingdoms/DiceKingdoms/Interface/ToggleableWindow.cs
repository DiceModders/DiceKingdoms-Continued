using UnityEngine;

namespace DiceKingdoms.Interface
{
	public class ToggleableWindow : MonoBehaviour
	{
		public bool Opened => gameObject.activeSelf;

		public void Toggle()
		{
			gameObject.SetActive(!gameObject.activeSelf);
		}

		public void Open()
		{
			gameObject.SetActive(true);
		}

		public void Close()
		{
			gameObject.SetActive(false);
		}
	}
}
