using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceKingdoms.Environment
{
	public class DayNightCycle : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Light sun;

		[SerializeField]
		private Volume dayVolume;

		[SerializeField]
		private Volume nightVolume;

		[Header("Sound")]
		[SerializeField]
		private Sound seaAmbientSound;

		[SerializeField]
		private Sound natureNightAmbientSound;

		[Header("Constants")]
		[SerializeField]
		private AnimationCurve sunIntensity;

		[SerializeField]
		private float timeOfDaySmoothing;

		[SerializeField]
		private float cloudinessSmoothing;

		private float sunYaw;

		private float sunMaxIntensity;

		private AudioSources audioSources;

		private AudioSources.AllocatedSource? seaAudio;

		private AudioSources.AllocatedSource? nightAudio;

		[Header("State")]
		[SerializeField]
		private float timeOfDay;

		private float cloudiness;

		[SerializeField]
		private float targetTimeOfDay;

		private float targetCloudiness;

		// Setter = target the cycle eases to (each turn phase sets its own on Enter).
		public float TimeOfDay
		{
			get
			{
				return timeOfDay;
			}
			set
			{
				targetTimeOfDay = value;
			}
		}

		// Setter = target the cloudiness eases to.
		public float Cloudiness
		{
			get
			{
				return cloudiness;
			}
			set
			{
				targetCloudiness = value;
			}
		}

		// Rebuild: lighting is written only when the time of day or the cloudiness moved (they stop once converged).
		private float appliedTimeOfDay = float.NaN;

		private float appliedCloudiness = float.NaN;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			sunYaw = sun.transform.localEulerAngles.y;
			sunMaxIntensity = sun.intensity;
		}

		protected void Update()
		{
			UpdateTimeOfDay();
			ApplyTimeOfDay(timeOfDay);
		}

		// Time of day eases forward only (wraps at 1); cloudiness eases both ways. Factors clamped to [0, 1].
		private void UpdateTimeOfDay()
		{
			float delta = targetTimeOfDay - timeOfDay;
			while (delta < 0f)
			{
				delta += 1f;
			}
			float step = Mathf.Clamp(Time.deltaTime * timeOfDaySmoothing, 0f, 1f);
			timeOfDay = step * delta + timeOfDay;
			while (timeOfDay >= 1f)
			{
				timeOfDay += -1f;
			}
			float cloudStep = Mathf.Clamp(Time.deltaTime * cloudinessSmoothing, 0f, 1f);
			cloudiness = cloudStep * (targetCloudiness - cloudiness) + cloudiness;
		}

		// Sun pitch = time x 360 deg (yaw kept), intensity = curve(time) x (1 - cloudiness) x max; day volume weight = that
		// factor, night = 1 - factor; the sea and night-nature ambient loops are restarted when not playing.
		private void ApplyTimeOfDay(float timeOfDay)
		{
			if (timeOfDay != appliedTimeOfDay || cloudiness != appliedCloudiness)
			{
				appliedTimeOfDay = timeOfDay;
				appliedCloudiness = cloudiness;
				sun.transform.localEulerAngles = new Vector3(timeOfDay * 360f, sunYaw, 0f);
				float factor = (1f - cloudiness) * sunIntensity.Evaluate(timeOfDay);
				sun.intensity = factor * sunMaxIntensity;
				dayVolume.weight = factor;
				nightVolume.weight = 1f - factor;
			}
			if (!seaAudio.HasValue || !seaAudio.GetValueOrDefault().IsActive)
			{
				seaAudio = audioSources.Play(seaAmbientSound, null);
			}
			if (!nightAudio.HasValue || !nightAudio.GetValueOrDefault().IsActive)
			{
				nightAudio = audioSources.Play(natureNightAmbientSound, null);
			}
		}
	}
}
