using UnityEngine;
using UnityEngine.EventSystems;
using Utility.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Shows a cursor variation (priority 0) while the pointer is over this UI element.</summary>
	public class HooverCursor : MonoBehaviour, IPointerEnterHandler, IEventSystemHandler, IPointerExitHandler
	{
		[SerializeField]
		private CursorVariation cursorVariation;

		private CursorHelper.Override? cursorOverride;

		private void OnDisable()
		{
			EndOverride();
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
			if (!cursorOverride.HasValue)
				cursorOverride = CursorHelper.StartOverride(cursorVariation, 0f);
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			EndOverride();
		}

		private void EndOverride()
		{
			if (!cursorOverride.HasValue)
				return;
			CursorHelper.EndOverride(cursorOverride.Value);
			cursorOverride = null;
		}
	}
}
