using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// One line of the game log / chat: shown until displayUntil (unscaled time), fading out over the last fadeDuration.
	public class LogMessage : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Label label;

		[Header("Constants")]
		[SerializeField]
		private float displayDuration;

		[SerializeField]
		private float fadeDuration;

		private float displayUntil;

		private Log.Entry entry;

		// Rebuild: last written alpha (the label is only touched when it changes).
		private float shownAlpha = -1f;

		/// <summary>Rebuild (built-in Tweaks chat / event seconds): this line's display time, set before <see cref="Entry"/>.</summary>
		public float DisplayDuration
		{
			get => displayDuration;
			set => displayDuration = value;
		}

		// Setting it shows the text and keeps it at least displayDuration minus the entry's age.
		public Log.Entry Entry
		{
			get
			{
				return entry;
			}
			set
			{
				entry = value;
				label.SetText(value.Message);
				displayUntil = math.max(displayUntil, displayDuration - value.Age + Time.unscaledTime);
				RefreshDisplay();
			}
		}

		public void Display(float duration)
		{
			displayUntil = math.max(displayUntil, Time.unscaledTime + duration);
			RefreshDisplay();
		}

		private void RefreshDisplay()
		{
			float now = Time.unscaledTime;
			if (now < displayUntil)
			{
				if (!gameObject.activeSelf)
				{
					gameObject.SetActive(true);
				}
				float alpha = math.clamp((displayUntil - now) / fadeDuration, 0f, 1f);
				if (alpha != shownAlpha)
				{
					shownAlpha = alpha;
					label.Alpha = alpha;
				}
			}
			else if (gameObject.activeSelf)
			{
				gameObject.SetActive(false);
			}
		}

		protected void Update()
		{
			RefreshDisplay();
		}
	}
}
