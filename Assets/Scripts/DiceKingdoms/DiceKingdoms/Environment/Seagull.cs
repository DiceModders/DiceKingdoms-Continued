using System;
using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;
using Utility;
using Utility.Spline;

namespace DiceKingdoms.Environment
{
	// Ambient seagull: idle on a point of interest -> take off -> fly (to a free point of interest in range, picked by
	// weight, else to a random point around) -> land -> idle. Moves along Hermite splines at a speed that eases from
	// the previous segment's speed to the next one's. Starts in flight from where it was placed.
	public class Seagull : MonoBehaviour
	{
		[Serializable]
		private struct State
		{
			public enum Kind
			{
				IDLE = 0,
				TAKEOFF = 1,
				FLY = 2,
				LAND = 3
			}

			// Below this squared horizontal length the heading is kept (straight up / down).
			private const double MIN_HEADING_SQ = 0.001;

			public Kind kind;

			public float3 position;

			private float3 direction;

			public quaternion rotation;

			private float speed;

			private float progress;

			private CubicHermite? splineOpt;

			private float startSpeed;

			private float endSpeed;

			private float? durationOpt;

			public CubicHermite? Spline => splineOpt;

			public bool ShouldExit => progress >= 1f;

			public float Speed => speed;

			// Along a spline: progress advances by distance (speed / |derivative|); timed states by duration.
			public void Update(float dt)
			{
				if (splineOpt.HasValue)
				{
					CubicHermite spline = splineOpt.GetValueOrDefault();
					float3 derivative = spline.derivative[progress];
					progress = math.max(0f, math.min(1f, speed * dt / math.length(derivative) + progress));
					position = spline[progress];
					direction = math.normalize(derivative);
					if ((double)(direction.x * direction.x + direction.z * direction.z) >= MIN_HEADING_SQ)
					{
						rotation = quaternion.LookRotation(direction.xz.X0Y(), new float3(0f, 1f, 0f));
					}
				}
				else if (durationOpt.HasValue)
				{
					progress = math.max(0f, math.min(1f, dt / durationOpt.GetValueOrDefault() + progress));
				}
				speed = (endSpeed - startSpeed) * progress + startSpeed;
			}

			public void Transition(Kind kind, float duration)
			{
				this.kind = kind;
				progress = 0f;
				splineOpt = null;
				startSpeed = speed;
				endSpeed = speed;
				durationOpt = duration;
			}

			public void Transition(Kind kind, float3 position, float3 direction, float speed, float tangentLength)
			{
				this.kind = kind;
				progress = 0f;
				splineOpt = new CubicHermite(new CubicHermite.Point(this.position, this.direction * tangentLength),
					new CubicHermite.Point(position, direction * tangentLength));
				startSpeed = this.speed;
				endSpeed = speed;
				durationOpt = null;
			}

			public void Idle(float duration)
			{
				Transition(Kind.IDLE, duration);
			}

			// Leaves straight up and ends heading horizontally towards the offset (local to the current rotation).
			public void Takeoff(float3 localOffset, float speed, float tangentLength)
			{
				float3 offset = math.mul(rotation, localOffset);
				direction = new float3(0f, 1f, 0f);
				Transition(Kind.TAKEOFF, position + offset, math.normalize(offset.xz.X0Y()), speed, tangentLength);
			}

			// Ends straight down at the offset (local to the current rotation).
			public void Land(float3 localOffset, float speed, float tangentLength)
			{
				Transition(Kind.LAND, position + math.mul(rotation, localOffset), new float3(0f, -1f, 0f), speed, tangentLength);
			}

			public void Fly(float3 position, float3 direction, float tangentLength)
			{
				Transition(Kind.FLY, position, direction, speed, tangentLength);
			}

			// In flight with its segment finished, heading along the rotation.
			public static State Init(float3 position, quaternion rotation, float speed)
			{
				return new State
				{
					kind = Kind.FLY,
					position = position,
					rotation = rotation,
					direction = math.mul(rotation, new float3(0f, 0f, 1f)),
					progress = 1f,
					speed = speed,
					startSpeed = speed,
					endSpeed = speed
				};
			}
		}

		private static readonly int animatorTakeoff = Animator.StringToHash("takeoff");

		private static readonly int animatorLand = Animator.StringToHash("land");

		private static readonly int animatorFlyCycle = Animator.StringToHash("fly-cycle");

		[Header("Idle")]
		[SerializeField]
		private float2 idleDurationRange;

		[Header("Fly")]
		[SerializeField]
		private float flySpeed;

		[SerializeField]
		private float flyTangentLength;

		[SerializeField]
		private float2 randomFlyDistanceRange;

		[SerializeField]
		private float2 randomFlyAltitudeRange;

		[SerializeField]
		private float2 pointOfInterestDistanceRange;

		[SerializeField]
		private float flyCyclePeriod;

		[Header("Land")]
		[SerializeField]
		private float3 landOffset;

		[SerializeField]
		private float landTangentLength;

		[SerializeField]
		private float landSpeed;

		[Header("Takeoff")]
		[SerializeField]
		private float3 takeoffOffset;

		[SerializeField]
		private float takeoffTangentLenght;

		private Animator animator;

		private Unity.Mathematics.Random random;

		private State state;

		private SeagullPointOfInterest pointOfInterest;

		// Weight of a point of interest for this seagull (0 when taken or out of range); cached delegate.
		private Func<SeagullPointOfInterest, float> scoreOfPointOfInterest;

		protected void Awake()
		{
			animator = GetComponent<Animator>();
			random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			scoreOfPointOfInterest = Score;
		}

		protected void OnEnable()
		{
			Transform self = transform;
			state = State.Init(self.position, self.rotation, flySpeed);
			pointOfInterest = null;
		}

		protected void OnDisable()
		{
			Occupy(null);
		}

		private void Occupy([CanBeNull] SeagullPointOfInterest pointOfInterest)
		{
			if (this.pointOfInterest != null)
			{
				this.pointOfInterest.Leave(this);
			}
			if (pointOfInterest != null)
			{
				pointOfInterest.Occupy(this);
			}
			this.pointOfInterest = pointOfInterest;
		}

		protected void Update()
		{
			float dt = Time.deltaTime;
			state.Update(dt);
			transform.SetPositionAndRotation(state.position, state.rotation);
			if (state.ShouldExit)
			{
				switch (state.kind)
				{
					case State.Kind.IDLE:
						Takeoff();
						break;
					case State.Kind.TAKEOFF:
						Fly();
						break;
					case State.Kind.FLY:
						if (pointOfInterest != null)
						{
							Land();
						}
						else
						{
							Fly();
						}
						break;
					case State.Kind.LAND:
						Idle();
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}
			if (state.kind == State.Kind.FLY && random.NextFloat() < dt / flyCyclePeriod)
			{
				animator.SetTrigger(animatorFlyCycle);
			}
		}

		private void Idle()
		{
			state.Idle(random.NextFloat(idleDurationRange.x, idleDurationRange.y));
		}

		private void Takeoff()
		{
			Occupy(null);
			state.Takeoff(takeoffOffset, flySpeed, takeoffTangentLenght);
			animator.SetTrigger(animatorTakeoff);
			animator.ResetTrigger(animatorLand);
		}

		// To a free point of interest in range (weighted pick), arriving so that the landing offset ends on it;
		// otherwise to a random point at a random distance and altitude around the current position.
		private void Fly()
		{
			if (AnyAvailable())
			{
				Occupy(random.NextWeightedSample(SeagullPointOfInterest.instances, scoreOfPointOfInterest));
				quaternion heading = quaternion.LookRotation(random.NextFloat2Direction().X0Y(), new float3(0f, 1f, 0f));
				float3 offset = math.mul(heading, landOffset);
				state.Transition(State.Kind.FLY, pointOfInterest.Position - offset, math.normalize(offset), state.Speed, flyTangentLength);
				return;
			}
			float3 ground = state.position.xz.X0Y();
			float distance = random.NextFloat(randomFlyDistanceRange.x, randomFlyDistanceRange.y);
			float3 away = random.NextFloat2Direction().X0Y();
			float altitude = random.NextFloat(randomFlyAltitudeRange.x, randomFlyAltitudeRange.y);
			float3 target = ground + away * distance + new float3(0f, altitude, 0f);
			state.Transition(State.Kind.FLY, target, random.NextFloat2Direction().X0Y(), state.Speed, flyTangentLength);
		}

		private void Land()
		{
			state.Land(landOffset, landSpeed, landTangentLength);
			animator.SetTrigger(animatorLand);
			animator.ResetTrigger(animatorTakeoff);
		}

		public void OnPointOfInterestRemoved()
		{
			pointOfInterest = null;
			if (state.kind == State.Kind.IDLE)
			{
				Takeoff();
			}
		}

		private bool AnyAvailable()
		{
			var instances = SeagullPointOfInterest.instances;
			for (int i = 0; i < instances.Count; i++)
			{
				if (Available(instances[i]))
				{
					return true;
				}
			}
			return false;
		}

		private bool Available(SeagullPointOfInterest pointOfInterest)
		{
			if (pointOfInterest.Occupied)
			{
				return false;
			}
			float distanceSq = math.distancesq(state.position, pointOfInterest.Position);
			return FloatMath.Sq(pointOfInterestDistanceRange.x) <= distanceSq && distanceSq <= FloatMath.Sq(pointOfInterestDistanceRange.y);
		}

		private float Score(SeagullPointOfInterest pointOfInterest)
		{
			return Available(pointOfInterest) ? pointOfInterest.weight : 0f;
		}
	}
}
