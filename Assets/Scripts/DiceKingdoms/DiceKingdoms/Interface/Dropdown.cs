using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>TMP dropdown over arbitrary values; options are the rendered labels at SetEntries time.</summary>
	// Rebuild: implements the click / submit handlers only to finish the list TMP_Dropdown just opened (TMP_Dropdown, the
	// earlier component on the same object, runs first): see FitOpenList.
	public class Dropdown : MonoBehaviour, IPointerClickHandler, ISubmitHandler
	{
		[SerializeField]
		private TMP_Dropdown dropdown;

		public Action<object> onSelect = NoSelect;

		private object[] values;

		private UnityAction<int> onDropdownChanged;

		public object SelectedValue
		{
			get
			{
				return values[dropdown.value];
			}
			set
			{
				dropdown.value = System.Array.IndexOf(values, value);
			}
		}

		public bool Interactable
		{
			get
			{
				return dropdown.interactable;
			}
			set
			{
				dropdown.interactable = value;
			}
		}

		private static void NoSelect(object _)
		{
		}

		protected void Awake()
		{
			dropdown.onValueChanged.AddListener(onDropdownChanged ??= OnDropdownChanged);
		}

		public void SetEntries(List<(StructuredText label, object value)> entries)
		{
			object[] newValues = new object[entries.Count];
			List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>(entries.Count);
			for (int i = 0; i < entries.Count; i++)
			{
				newValues[i] = entries[i].value;
				options.Add(new TMP_Dropdown.OptionData(entries[i].label.Render()));
			}
			values = newValues;
			dropdown.options = options;
		}

		private void OnDropdownChanged(int index)
		{
			onSelect?.Invoke(values[index]);
		}

		public void OnPointerClick(PointerEventData eventData)
		{
			FitOpenList();
		}

		public void OnSubmit(BaseEventData eventData)
		{
			FitOpenList();
		}

		// Rebuild: TMP_Dropdown.Show shrinks the list to exactly its items, so its ScrollRect (AutoHideAndExpandViewport) decides
		// "scrolling needed" from content height > view height + 0.01, measured through world corners. On the HUD canvas (plane
		// distance 0.11: one canvas unit = 0.00008 world units, with the camera hundreds of units from the origin) float rounding is
		// far larger than 0.01, so a short list randomly kept the scrollbar's column (viewport 15 units narrower: the item highlight
		// stopped short under the arrow) or flickered the bar. When every item fits, the list gets no scrollbar: the viewport spans
		// the list and the highlight the whole item, as when the ScrollRect decides right. Long lists keep their scrollbar.
		private void FitOpenList()
		{
			if (dropdown == null || !dropdown.IsExpanded)
			{
				return;
			}
			Transform list = dropdown.transform.Find("Dropdown List");
			if (list == null || !list.TryGetComponent(out ScrollRect scroll) || scroll.content == null || scroll.viewport == null)
			{
				return;
			}
			if (scroll.content.rect.height > ((RectTransform)list).rect.height + 0.5f)
			{
				return;
			}
			Scrollbar bar = scroll.verticalScrollbar;
			scroll.verticalScrollbar = null;
			scroll.vertical = false;
			if (bar != null)
			{
				bar.gameObject.SetActive(false);
			}
			RectTransform view = scroll.viewport;
			view.anchorMin = Vector2.zero;
			view.anchorMax = Vector2.one;
			view.sizeDelta = Vector2.zero;
			view.anchoredPosition = Vector2.zero;
		}
	}
}
