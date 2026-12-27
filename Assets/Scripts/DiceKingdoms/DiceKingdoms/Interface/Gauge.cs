using System.Collections.Generic;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Horizontal gauge of `size` steps: one tick per inner step and coloured sections between the boundaries
	// 0, interSections..., size (positions in proportion to the rect width).
	// Rebuild: lays out only when something changed (SetDirty / rect resize) instead of every frame.
	[RequireComponent(typeof(RectTransform))]
	public class Gauge : MonoBehaviour
	{
		public int size;

		public List<RectTransform> sectionPrefabs;

		public List<int> interSections;

		public RectTransform tickPrefab;

		public RectTransform tickBigPrefab;

		public RectTransform sectionsHolder;

		public RectTransform ticksHolder;

		private readonly List<RectTransform> sections = new List<RectTransform>();

		private RectTransform rectTransform;

		protected void Awake()
		{
			rectTransform = GetComponent<RectTransform>();
			InstantiateSections();
		}

		// Call after changing size or interSections.
		public void SetDirty()
		{
			enabled = true;
		}

		protected void OnRectTransformDimensionsChange()
		{
			enabled = true;
		}

		private void Update()
		{
			if (ticksHolder.childCount != Mathf.Max(size - 1, 0))
			{
				InstantiateTicks();
			}
			for (int i = 0; i < sections.Count; i++)
			{
				RectTransform section = sections[i];
				float start = P(i);
				section.anchoredPosition = Vector2.right * start;
				section.sizeDelta = new Vector2(P(i + 1) - start, section.sizeDelta.y);
			}
			enabled = false;
		}

		private float P(int i)
		{
			return ScreenPos(SectionPos(i));
		}

		private int SectionPos(int i)
		{
			if (i == 0)
			{
				return 0;
			}
			if (i == sections.Count)
			{
				return size;
			}
			return interSections[i - 1];
		}

		public float ScreenPos(int p)
		{
			if (size == 0)
			{
				return 0f;
			}
			return p * rectTransform.sizeDelta.x / size;
		}

		private void InstantiateSections()
		{
			sections.Clear();
			while (sectionsHolder.childCount > 0)
			{
				DestroyImmediate(sectionsHolder.GetChild(0).gameObject);
			}
			for (int i = 0; i < sectionPrefabs.Count; i++)
			{
				sections.Add(Instantiate(sectionPrefabs[i], sectionsHolder));
			}
		}

		private void InstantiateTicks()
		{
			// Last first, once per child (a non-pooled child is destroyed at frame end and would not leave at once).
			for (int i = ticksHolder.childCount - 1; i >= 0; i--)
			{
				Pool.Free(ticksHolder.GetChild(i).gameObject);
			}
			for (int i = 1; i < size; i++)
			{
				RectTransform tick = Pool.Allocate(tickPrefab, ticksHolder);
				tick.anchoredPosition = Vector2.right * ScreenPos(i);
			}
		}
	}
}
