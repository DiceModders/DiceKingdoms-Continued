using UnityEngine;
using Utility.Silhouette;

namespace DiceKingdoms.Interface
{
	// One edge piece of a tile highlight: pulses its scale (1 + amplitude * sin) and carries the cursor colour.
	public class TileCursorPart : MonoBehaviour
	{
		[SerializeField]
		private float animationAmplitude;

		[SerializeField]
		private float animationPeriod;

		[SerializeField]
		private Renderer renderer;

		[SerializeField]
		private Silhouette silhouette;

		public float Phase { get; set; }

		public Color Color
		{
			set
			{
				ColoredPaperOverrides.SlowSetTint(renderer, new ColoredPaperUtils.TintColors
				{
					color = value,
					emission = ColoredPaperUtils.TintColors.DEFAULT.emission
				});
				silhouette.Color = value;
			}
		}

		private void Update()
		{
			float scale = Mathf.Sin(2f * Mathf.PI * (Time.time / animationPeriod + Phase)) * animationAmplitude + 1f;
			transform.localScale = new Vector3(scale, scale, scale);
		}
	}
}
