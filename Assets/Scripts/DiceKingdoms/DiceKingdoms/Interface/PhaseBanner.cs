using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Big phase title: slides in from 1024 px above (icons from below) on enable, slides out after disappearAfter,
	// switches itself off after disableAfter. Spring/damper motion, dt capped at 0.05 s.
	public class PhaseBanner : MonoBehaviour
	{
		[Header("Constants")]
		[SerializeField]
		private float disappearAfter;

		[SerializeField]
		private float disableAfter;

		[SerializeField]
		private float bannerSpring;

		[SerializeField]
		private float bannerDamper;

		[SerializeField]
		private float iconsSpring;

		[SerializeField]
		private float iconsDamper;

		[SerializeField]
		[Header("References")]
		private RectTransform banner;

		[SerializeField]
		private RectTransform icons;

		[SerializeField]
		[Header("Sounds")]
		private Sound appearSound;

		[SerializeField]
		private Sound disappearSound;

		private const float OFFSET = 1024f;

		private const float MAX_DELTA_TIME = 0.05f;

		private float2 bannerRest;

		private float2 iconsRest;

		private float2 bannerTarget;

		private float2 iconsTarget;

		private float2 bannerPosition;

		private float2 iconsPosition;

		private float2 bannerVelocity;

		private float2 iconsVelocity;

		private float? disappearTime;

		private float? disableTime;

		// = ITurnPhase.BannerDuration (Ready and the phase timer wait for it).
		public float Duration => disappearAfter;

		// Rebuild: Awake only stores the rest positions; the original also called Appear here, so the first
		// activation played the appear sound twice (Awake + OnEnable).
		protected void Awake()
		{
			bannerRest = banner.anchoredPosition;
			iconsRest = icons.anchoredPosition;
		}

		protected void OnEnable()
		{
			Appear();
		}

		protected void Update()
		{
			float time = Time.time;
			if (disableTime.HasValue && disableTime.Value < time)
			{
				disableTime = null;
				gameObject.SetActive(false);
			}
			if (disappearTime.HasValue && disappearTime.Value < time)
			{
				disappearTime = null;
				Disappear();
			}
			float dt = math.max(0f, math.min(MAX_DELTA_TIME, Time.deltaTime));
			bannerVelocity += ((bannerTarget - bannerPosition) * bannerSpring - bannerVelocity * bannerDamper) * dt;
			iconsVelocity += ((iconsTarget - iconsPosition) * iconsSpring - iconsVelocity * iconsDamper) * dt;
			bannerPosition += bannerVelocity * dt;
			iconsPosition += iconsVelocity * dt;
			banner.anchoredPosition = bannerPosition;
			icons.anchoredPosition = iconsPosition;
		}

		public void Enable()
		{
			gameObject.SetActive(true);
		}

		private void Appear()
		{
			float time = Time.time;
			disappearTime = time + disappearAfter;
			disableTime = time + disableAfter;
			bannerTarget = bannerRest;
			iconsTarget = iconsRest;
			bannerPosition = bannerRest + new float2(0f, OFFSET);
			iconsPosition = iconsRest - new float2(0f, OFFSET);
			banner.anchoredPosition = bannerPosition;
			icons.anchoredPosition = iconsPosition;
			AudioSources.instance.Play(appearSound, null);
		}

		private void Disappear()
		{
			bannerTarget = bannerRest + new float2(0f, OFFSET);
			iconsTarget = iconsRest + new float2(0f, OFFSET);
			AudioSources.instance.Play(disappearSound, null);
		}

		public void Disable()
		{
			gameObject.SetActive(false);
		}
	}
}
