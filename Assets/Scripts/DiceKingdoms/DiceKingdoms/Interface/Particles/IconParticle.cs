using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface.Particles
{
	// Pooled world-space icon thrown up from a point (billboard sprite), shrinking with distance to the camera.
	// On allocation it is pulled towards the ground plane by (1 - ReduceFactor) and launched with a random speed,
	// pitch and yaw (UnityEngine.Random); it ends after `lifetime`. PRES.
	public class IconParticle : MonoBehaviour
	{
		// Frame time cap (seconds).
		private const float MAX_DELTA_TIME = 0.05f;

		// Distance at which an icon is drawn at half size.
		private const float REDUCE_DISTANCE = 5f;

		[SerializeField]
		[Header("References")]
		private SpriteRenderer sprite;

		[Header("Constants")]
		[SerializeField]
		private float3 gravity;

		[SerializeField]
		private float minInitialVelocity;

		[SerializeField]
		private float maxInitialVelocity;

		[SerializeField]
		private float minInitialPitch;

		[SerializeField]
		private float maxInitialPitch;

		[SerializeField]
		private float lifetime;

		[SerializeField]
		private AnimationCurve sizeOverLifetime;

		[Header("Sounds")]
		[SerializeField]
		private Sound spawnSound;

		private Camera camera;

		protected AudioSources audioSources;

		private float3 velocity;

		private float startTime;

		private Transform cachedTransform;

		private Transform spriteTransform;

		public Sprite Sprite
		{
			set
			{
				sprite.sprite = value;
			}
		}

		// 0 at the camera, 0.5 at REDUCE_DISTANCE, towards 1 far away.
		private float ReduceFactor
		{
			get
			{
				float3 offset = (float3)camera.transform.position - (float3)cachedTransform.position;
				return 1f - 1f / (math.dot(offset, offset) / (REDUCE_DISTANCE * REDUCE_DISTANCE) + 1f);
			}
		}

		protected void Awake()
		{
			camera = Camera.main;
			audioSources = AudioSources.instance;
			cachedTransform = transform;
			spriteTransform = sprite.transform;
		}

		protected void Start()
		{
			Pool.RegisterOnAllocate(cachedTransform, OnAllocate);
		}

		protected void Update()
		{
			float dt = math.max(0f, math.min(MAX_DELTA_TIME, Time.deltaTime));
			velocity += gravity * dt;
			cachedTransform.position = (float3)cachedTransform.position + velocity * dt;
			float age = Time.time - startTime;
			float size = sizeOverLifetime.Evaluate(Mathf.Clamp01(age / lifetime)) * ReduceFactor;
			cachedTransform.localScale = Vector3.one * size;
			if (lifetime <= age)
			{
				Pool.Free(this);
				OnEnd();
			}
			spriteTransform.forward = camera.transform.forward;
		}

		private void OnAllocate()
		{
			startTime = Time.time;
			float3 position = cachedTransform.position;
			float3 up = -gravity * (1f / math.length(-gravity));
			float pull = math.dot(position, up) * (1f - ReduceFactor);
			cachedTransform.position = position - up * pull;
			float speed = UnityEngine.Random.Range(minInitialVelocity, maxInitialVelocity);
			float pitch = UnityEngine.Random.Range(minInitialPitch, maxInitialPitch) * Mathf.Deg2Rad;
			float yaw = UnityEngine.Random.value * 2f * math.PI;
			velocity = math.rotate(quaternion.EulerZXY(pitch, yaw, 0f), new float3(0f, 0f, 1f)) * speed;
			audioSources.Play(spawnSound, cachedTransform.position);
		}

		protected virtual void OnEnd()
		{
		}
	}
}
