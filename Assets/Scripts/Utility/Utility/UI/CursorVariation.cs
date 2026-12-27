using UnityEngine;

namespace Utility.UI
{
	/// <summary>Hardware cursor texture and hot spot.</summary>
	[CreateAssetMenu(fileName = "Cursor", menuName = "Utility/CursorVariation", order = 1)]
	public class CursorVariation : ScriptableObject
	{
		[SerializeField]
		private Texture2D texture;

		[SerializeField]
		private Vector2 hotSpot;

		public void Use()
		{
			Cursor.SetCursor(texture, hotSpot, CursorMode.Auto);
		}
	}
}
