using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Falling meteor: comes down at `angle` degrees with a random yaw, straight line at constant speed, reaching the
	// impact after `duration`; then the body hides, the smoke stops and the impact burst plays; freed once both
	// particle systems are done.
	public class MeteoriteVisual : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Transform body;

		[SerializeField]
		private ParticleSystem smokeParticles;

		[SerializeField]
		private ParticleSystem impactParticles;

		[Header("Constants")]
		[SerializeField]
		private float angle;

		[SerializeField]
		private float speed;

		[Header("Sounds")]
		[SerializeField]
		private Sound sound;

		private float3 startPosition;

		private float3 endPosition;

		private float startTime;

		private float endTime;

		private bool falling;

		public void Init(float3 impactPosition, float duration)
		{
			startTime = Time.time;
			endTime = startTime + duration;
			quaternion rotation = quaternion.EulerZXY(angle * Mathf.Deg2Rad, UnityEngine.Random.value * 2f * math.PI, 0f);
			float3 direction = math.mul(rotation, new float3(0f, 0f, 1f));
			endPosition = impactPosition;
			startPosition = impactPosition - direction * (duration * speed);
			falling = true;
			body.gameObject.SetActive(true);
			smokeParticles.gameObject.SetActive(true);
			impactParticles.gameObject.SetActive(false);
			transform.position = startPosition;
			if (AudioSources.instance != null)
			{
				AudioSources.instance.Play(sound, (Vector3)startPosition);
			}
		}

		private void Impact()
		{
			falling = false;
			body.gameObject.SetActive(false);
			smokeParticles.Stop();
			impactParticles.gameObject.SetActive(true);
		}

		protected void Update()
		{
			if (falling)
			{
				float t = math.max(0f, math.min(1f, (Time.time - startTime) / (endTime - startTime)));
				transform.position = startPosition + (endPosition - startPosition) * t;
				if (Time.time >= endTime)
				{
					Impact();
				}
				return;
			}
			if (smokeParticles != null && smokeParticles.IsAlive())
			{
				return;
			}
			if (impactParticles != null && impactParticles.IsAlive())
			{
				return;
			}
			Pool.Free(gameObject);
		}
	}
}
