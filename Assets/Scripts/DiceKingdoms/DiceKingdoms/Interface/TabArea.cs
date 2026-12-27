using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceKingdoms.Interface
{
	/// <summary>Tab strip: a click on a title shows its content and hides the others; the first tab is selected on Awake.</summary>
	public class TabArea : MonoBehaviour, IPointerClickHandler, IEventSystemHandler
	{
		[Serializable]
		public struct TabDefinition
		{
			public TabAreaTabTitle title;

			public RectTransform content;
		}

		[SerializeField]
		private TabDefinition[] tabs;

		private readonly Dictionary<GameObject, int> titleIndex = new Dictionary<GameObject, int>();

		private Action<TabDefinition> m_OnSelectTab;

		public event Action<TabDefinition> OnSelectTab
		{
			add => m_OnSelectTab += value;
			remove => m_OnSelectTab -= value;
		}

		protected void Awake()
		{
			for (int i = 0; i < tabs.Length; i++)
				titleIndex[tabs[i].title.gameObject] = i;
			if (tabs.Length != 0)
				SelectTab(0);
		}

		private void SelectTab(int index)
		{
			for (int i = 0; i < tabs.Length; i++)
			{
				TabDefinition tab = tabs[i];
				bool selected = i == index;
				tab.title.Selected = selected;
				tab.content.gameObject.SetActive(selected);
				if (selected)
					m_OnSelectTab?.Invoke(tab);
			}
		}

		// The click reaches the area; the hovered list tells which title was hit.
		public void OnPointerClick(PointerEventData eventData)
		{
			List<GameObject> hovered = eventData.hovered;
			for (int i = 0; i < hovered.Count; i++)
			{
				if (titleIndex.TryGetValue(hovered[i], out int index))
				{
					SelectTab(index);
					return;
				}
			}
		}
	}
}
