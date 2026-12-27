using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Added at runtime by <see cref="BaseButton"/> to its UGUI Button's GameObject when the Button's target graphic is a
	/// disabled component (lobby castle / pennant, Discord / Steam buttons): a disabled graphic never raises its
	/// dirty-vertices callback, so the sprite swap is re-read after each event that can change the Button's state.
	/// Being added last, its handlers run after the Button's own on the same GameObject.
	/// </summary>
	[DisallowMultipleComponent]
	internal sealed class ButtonStateRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
		IPointerUpHandler, ISelectHandler, IDeselectHandler
	{
		internal BaseButton owner;

		private void Refresh()
		{
			if (owner != null)
				owner.RefreshState();
		}

		private void OnEnable() => Refresh();

		private void OnCanvasGroupChanged() => Refresh();

		public void OnPointerEnter(PointerEventData eventData) => Refresh();

		public void OnPointerExit(PointerEventData eventData) => Refresh();

		public void OnPointerDown(PointerEventData eventData) => Refresh();

		public void OnPointerUp(PointerEventData eventData) => Refresh();

		public void OnSelect(BaseEventData eventData) => Refresh();

		public void OnDeselect(BaseEventData eventData) => Refresh();
	}
}
