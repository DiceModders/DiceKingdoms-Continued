using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Spinner: the radial fill grows to full, flips direction, shrinks to empty, and so on (animation, runs only while active).</summary>
	public class LoadingIndicator : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Image image;

		[SerializeField]
		[Header("Constants")]
		private float speed;

		protected void Update()
		{
			float fill = image.fillAmount + (image.fillClockwise ? 1f : -1f) * Time.deltaTime * speed;
			if (fill >= 0f && fill <= 1f)
			{
				image.fillAmount = fill;
				return;
			}
			// Bounce off the bound and reverse.
			float bound = fill < 0f ? 0f : 1f;
			image.fillClockwise = !image.fillClockwise;
			image.fillAmount = bound - (fill - bound);
		}
	}
}
