using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// Resource icon flying from a die / producer / player summary to its HUD counter (canvas units). PRES, but the
	// launch angle is drawn from the match random passed by the harvest screen (as the original).
	// Pops out with a random angle, falls with damping, then after magnetDelay steers to the target and is collected
	// inside collectRadius.
	public class HarvestedResourceVisual : MonoBehaviour
	{
		// Frame time cap (seconds).
		private const float MAX_DELTA_TIME = 0.05f;

		[SerializeField]
		[Header("References")]
		private Image image;

		[SerializeField]
		[Header("Sprites")]
		private ResourceIcons resourceIcons;

		[Header("Constants")]
		[SerializeField]
		private float initialAngleMagnitude;

		[SerializeField]
		private float initialVelocity;

		[SerializeField]
		private float2 gravity;

		[SerializeField]
		private float damper;

		[SerializeField]
		private float magnetDelay;

		[SerializeField]
		private float magnetVelocity;

		[SerializeField]
		private float magnetAcceleration;

		[SerializeField]
		private float collectRadius;

		[SerializeField]
		private float growDelay;

		private Resource resource;

		private float startTime;

		private float2 position;

		private float2 velocity;

		private float2 target;

		private Transform cachedTransform;

		public bool Collected { get; private set; }

		public Resource Resource
		{
			get
			{
				return resource;
			}
			set
			{
				image.sprite = resourceIcons[value];
				resource = value;
			}
		}

		public Sprite Icon
		{
			set
			{
				image.sprite = value;
			}
		}

		// One draw: NextFloat for the launch angle in [-initialAngleMagnitude, initialAngleMagnitude] degrees.
		public void SetPath(ref Unity.Mathematics.Random random, float2 start, float2 end)
		{
			target = end;
			position = start;
			float min = -initialAngleMagnitude;
			float angle = ((initialAngleMagnitude - min) * random.NextFloat() + min) * Mathf.Deg2Rad;
			velocity = new float2((float)math.sin((double)angle), (float)math.cos((double)angle)) * initialVelocity;
			startTime = Time.time;
			if (cachedTransform == null)
			{
				cachedTransform = transform;
			}
			cachedTransform.localPosition = new Vector3(position.x, position.y, 0f);
			cachedTransform.localScale = Vector3.zero;
			Collected = false;
			enabled = true;
		}

		protected void Update()
		{
			if (Collected)
			{
				// Rebuild: nothing left to animate until the harvest screen frees it.
				enabled = false;
				return;
			}
			float time = Time.time;
			Transform self = cachedTransform != null ? cachedTransform : cachedTransform = transform;
			self.localScale = Vector3.one * math.max(0f, math.min(1f, (time - startTime) / growDelay));
			float dt = math.max(0f, math.min(MAX_DELTA_TIME, Time.deltaTime));
			if (time - startTime < magnetDelay)
			{
				velocity += (gravity - velocity * damper) * dt;
			}
			else
			{
				float2 toTarget = target - position;
				float2 wanted = toTarget * (1f / math.sqrt(math.dot(toTarget, toTarget))) * magnetVelocity;
				velocity = Vector2.MoveTowards(velocity, wanted, dt * magnetAcceleration);
			}
			position += velocity * dt;
			float2 remaining = target - position;
			if (math.dot(remaining, remaining) <= collectRadius * collectRadius)
			{
				position = target;
				Collected = true;
			}
			self.localPosition = new Vector3(position.x, position.y, 0f);
		}
	}
}
