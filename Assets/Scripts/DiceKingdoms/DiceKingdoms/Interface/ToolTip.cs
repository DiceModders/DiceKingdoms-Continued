using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Tooltip panel placed at a screen position, clamped inside its parent rect.</summary>
	public class ToolTip : MonoBehaviour
	{
		[SerializeField]
		private Label label;

		private RectTransform rectTransform;

		private RectTransform parent;

		private RectTransform canvas;

		private LayoutElement textLayout;

		public StructuredText Text
		{
			set
			{
				label.SetText(value);
			}
		}

		/// <summary>Rebuild: a text whose lines wrap at <paramref name="maxWidth"/> canvas units (0: as wide as its longest line, as in the original).</summary>
		public void Show(StructuredText text, float maxWidth)
		{
			Text = text;
			if (textLayout == null)
			{
				if (maxWidth <= 0f)
					return;
				textLayout = label.gameObject.AddComponent<LayoutElement>();
			}
			TextMeshProUGUI visual = label.GetComponent<TextMeshProUGUI>();
			bool wrap = maxWidth > 0f && visual.GetPreferredValues(visual.text, float.PositiveInfinity, float.PositiveInfinity).x > maxWidth;
			textLayout.preferredWidth = wrap ? maxWidth : -1f;
		}

		protected void Awake()
		{
			rectTransform = GetComponent<RectTransform>();
			parent = transform.parent.GetComponent<RectTransform>();
			canvas = GetComponentInParent<Canvas>().GetComponent<RectTransform>();
		}

		// Screen pixels -> canvas units, then clamped to +-(parent size - own size).
		public void SetScreenPosition(float2 position)
		{
			float2 limit = (float2)(Vector2)(parent.rect.size - rectTransform.rect.size);
			float2 canvasSize = (Vector2)canvas.sizeDelta;
			float2 local = canvasSize * (position / new float2(Screen.width, Screen.height));
			rectTransform.anchoredPosition = (Vector2)math.max(-limit, math.min(limit, local));
		}
	}
}
