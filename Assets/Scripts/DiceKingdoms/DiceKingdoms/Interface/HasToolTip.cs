using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;

namespace DiceKingdoms.Interface
{
	/// <summary>Tooltip source: text from initialText, the localized string (when it loads/changes) or set by code.</summary>
	public class HasToolTip : MonoBehaviour, IPointerEnterHandler, IEventSystemHandler, IPointerExitHandler
	{
		[SerializeField]
		[TextArea]
		private string initialText;

		[SerializeField]
		private LocalizedString localizedInitialText;

		public StructuredText text;

		/// <summary>Rebuild: lines longer than this many canvas units wrap (0: the tooltip is as wide as its longest line, as in the original).</summary>
		[System.NonSerialized]
		public float maxWidth;

		private ToolTips toolTips;

		private LocalizedString.ChangeHandler onLocalizedTextChanged;

		protected void Awake()
		{
			toolTips = FindFirstObjectByType<ToolTips>();
			UpdateInitialText(initialText);
		}

		private void OnEnable()
		{
			// a component added by code has no localized text in a player build
			if (localizedInitialText != null)
				localizedInitialText.StringChanged += onLocalizedTextChanged ??= UpdateInitialText;
		}

		private void OnDisable()
		{
			if (localizedInitialText != null && onLocalizedTextChanged != null)
				localizedInitialText.StringChanged -= onLocalizedTextChanged;
			if (toolTips != null)
				toolTips.Exit(this);
		}

		// Blank values keep the current text.
		private void UpdateInitialText(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
				return;
			text = new StructuredText($"{value}");
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
			if (toolTips != null)
				toolTips.Enter(this);
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			if (toolTips != null)
				toolTips.Exit(this);
		}
	}
}
