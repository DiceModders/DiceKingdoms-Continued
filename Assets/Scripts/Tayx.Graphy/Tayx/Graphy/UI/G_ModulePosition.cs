using UnityEngine;

namespace Tayx.Graphy.UI
{
	// Corner placement shared by the modules: anchors to the corner, distance = |original position| + offset.
	public static class G_ModulePosition
	{
		public static void Apply(RectTransform rectTransform, Vector2 origPosition, GraphyManager.ModulePosition position, Vector2 offset)
		{
			if (position == GraphyManager.ModulePosition.FREE)
			{
				return;
			}
			rectTransform.anchoredPosition = origPosition;
			float xSideOffset = Mathf.Abs(rectTransform.anchoredPosition.x) + offset.x;
			float ySideOffset = Mathf.Abs(rectTransform.anchoredPosition.y) + offset.y;
			switch (position)
			{
				case GraphyManager.ModulePosition.TOP_LEFT:
					rectTransform.anchorMax = Vector2.up;
					rectTransform.anchorMin = Vector2.up;
					rectTransform.anchoredPosition = new Vector2(xSideOffset, -ySideOffset);
					break;
				case GraphyManager.ModulePosition.TOP_RIGHT:
					rectTransform.anchorMax = Vector2.one;
					rectTransform.anchorMin = Vector2.one;
					rectTransform.anchoredPosition = new Vector2(-xSideOffset, -ySideOffset);
					break;
				case GraphyManager.ModulePosition.BOTTOM_LEFT:
					rectTransform.anchorMax = Vector2.zero;
					rectTransform.anchorMin = Vector2.zero;
					rectTransform.anchoredPosition = new Vector2(xSideOffset, ySideOffset);
					break;
				case GraphyManager.ModulePosition.BOTTOM_RIGHT:
					rectTransform.anchorMax = Vector2.right;
					rectTransform.anchorMin = Vector2.right;
					rectTransform.anchoredPosition = new Vector2(-xSideOffset, ySideOffset);
					break;
			}
		}
	}
}
