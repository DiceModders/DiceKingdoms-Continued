using UnityEngine;
using UnityEngine.InputSystem;

namespace Utility.Input
{
	/// <summary>Enables an input action asset once at start.</summary>
	public class EnableInputActions : MonoBehaviour
	{
		[SerializeField]
		private InputActionAsset actions;

		protected void Start()
		{
			actions.Enable();
		}
	}
}
