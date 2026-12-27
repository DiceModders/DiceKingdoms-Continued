using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Tech-tree connector: three axis-aligned bars (horizontal from the source port to the middle, vertical,
	/// horizontal to the target port), tinted by the source technology's state.
	/// </summary>
	public class TechnologyLink : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private RectTransform partFrom;

		[SerializeField]
		private RectTransform partVertical;

		[SerializeField]
		private RectTransform partTo;

		[SerializeField]
		private Image[] images;

		[Header("Parameters")]
		[SerializeField]
		private float width;

		[SerializeField]
		private Color colorLearnt;

		[SerializeField]
		private Color colorLearnable;

		[SerializeField]
		private Color colorLocked;

		private TechnologyState state;

		// Original setter always re-tints; the rebuild only when the state changes (or the first time).
		private bool stateApplied;

		public TechnologyState State
		{
			get
			{
				return state;
			}
			set
			{
				if (stateApplied && state == value)
					return;
				state = value;
				stateApplied = true;
				OnStateChanged();
			}
		}

		// Rect (offsets from its anchors) covering the segment, widened by width on every side.
		private void SetPartLine(RectTransform part, float2 from, float2 to)
		{
			part.offsetMin = math.min(from, to) - width;
			part.offsetMax = math.max(from, to) + width;
		}

		public void SetPath(float2 from, float2 to)
		{
			float dx = to.x - from.x;
			float middleFrom = from.x + dx * 0.5f;
			float middleTo = to.x - dx * 0.5f;
			SetPartLine(partFrom, from, new float2(middleFrom, from.y));
			SetPartLine(partVertical, new float2(middleFrom, from.y), new float2(middleTo, to.y));
			SetPartLine(partTo, new float2(middleTo, to.y), to);
		}

		private void OnStateChanged()
		{
			Color color;
			switch (state)
			{
				case TechnologyState.LEARNT:
					color = colorLearnt;
					break;
				case TechnologyState.LEARNABLE:
					color = colorLearnable;
					break;
				case TechnologyState.LOCKED:
					color = colorLocked;
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			for (int i = 0; i < images.Length; i++)
				images[i].color = color;
		}
	}
}
