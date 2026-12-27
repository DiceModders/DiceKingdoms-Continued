using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;

namespace DiceKingdoms.Interface
{
	// One die of the harvest screen (PRES). The face is decided by the game first; Roll pre-computes a whole physical
	// throw (32 free falls between bounces), turns it so the requested face ends on top and shifts it to the
	// destination, glides the die to the throw's start pose, then plays the throw back. Same maths, constants and
	// random sources as the original (Random.Range seed, Unity.Mathematics.Random draws, Random.onUnitSphere).
	// Rebuild: the component disables itself while idle (no per-frame work) and reuses its free-fall buffer. The throw is
	// the original's (it may start / bounce beyond the screen edge, as in the original game).
	public class Dice : MonoBehaviour
	{
		public readonly struct Face
		{
			public static readonly Face PX = new Face(0, new float3(1f, 0f, 0f));

			public static readonly Face NX = new Face(1, new float3(-1f, 0f, 0f));

			public static readonly Face PY = new Face(2, new float3(0f, 1f, 0f));

			public static readonly Face NY = new Face(3, new float3(0f, -1f, 0f));

			public static readonly Face PZ = new Face(4, new float3(0f, 0f, 1f));

			public static readonly Face NZ = new Face(5, new float3(0f, 0f, -1f));

			// Index i is VALUES[i] (the original looked faces up with Array.IndexOf).
			public static readonly Face[] VALUES = { PX, NX, PY, NY, PZ, NZ };

			public int Index { get; }

			public float3 Up { get; }

			// Turns the die's up axis (0, 1, 0) onto this face's normal.
			public quaternion Rotation { get; }

			public Face(int index, float3 up)
			{
				Index = index;
				Up = up;
				Rotation = Quaternion.FromToRotation(Vector3.up, up);
			}
		}

		private readonly struct InterpolationState
		{
			private readonly InterpolationTrajectory trajectory;

			public float StartTime { get; }

			public float EndTime => StartTime + trajectory.duration;

			public float3 Position(float time)
			{
				return trajectory.Position(time - StartTime);
			}

			public quaternion Rotation(float time)
			{
				return trajectory.Rotation(time - StartTime);
			}

			public InterpolationState(InterpolationTrajectory trajectory, float startTime)
			{
				this.trajectory = trajectory;
				StartTime = startTime;
			}
		}

		private readonly struct RollState
		{
			private readonly RollTrajectory trajectory;

			private readonly float3 offsetPosition;

			private readonly quaternion offsetRotation;

			public float StartTime { get; }

			public float EndTime => StartTime + trajectory.Duration;

			public float3 Position(float time)
			{
				return trajectory.Position(time - StartTime) + offsetPosition;
			}

			// The offset turns the die's body (applied first), so the trajectory's end face becomes the wanted one.
			public quaternion Rotation(float time)
			{
				return math.mul(trajectory.Rotation(time - StartTime), offsetRotation);
			}

			public float? Bounced(float time, float deltaTime)
			{
				return trajectory.Bounced(time - StartTime, deltaTime);
			}

			public RollState(RollTrajectory trajectory, float startTime, float3 offsetPosition, quaternion offsetRotation)
			{
				this.trajectory = trajectory;
				this.offsetPosition = offsetPosition;
				this.offsetRotation = offsetRotation;
				StartTime = startTime;
			}
		}

		private readonly struct InterpolationTrajectory
		{
			// Side step amplitude per unit of travelled distance.
			public const float SIDE_STEP = 0.15f;

			private readonly float3 startPosition;

			private readonly float3 endPosition;

			private readonly quaternion startRotation;

			private readonly quaternion endRotation;

			private readonly float3 sideStep;

			public readonly float duration;

			// Rebuild: a zero duration is at its end at once (the original divided 0/0 on the first frame).
			private float Progress(float time)
			{
				if (!(duration > 0f))
				{
					return 1f;
				}
				return math.max(0f, math.min(1f, time / duration - 0f));
			}

			private float SmoothStep(float time)
			{
				float s = Progress(time);
				return (3f - (s + s)) * s * s;
			}

			// 0 at both ends, 1 half way.
			private float SideStepFactor(float time)
			{
				float s = Progress(time);
				return ((float)math.cos((double)((s + 0.5f) * (2f * math.PI))) + 1f) * 0.5f;
			}

			public float3 Position(float time)
			{
				return startPosition + (endPosition - startPosition) * SmoothStep(time) + sideStep * SideStepFactor(time);
			}

			public quaternion Rotation(float time)
			{
				return math.slerp(startRotation, endRotation, SmoothStep(time));
			}

			public InterpolationTrajectory(float3 startPosition, float3 endPosition, quaternion startRotation, quaternion endRotation, float duration, float3 sideStepDirection)
			{
				this.startPosition = startPosition;
				this.endPosition = endPosition;
				this.startRotation = startRotation;
				this.endRotation = endRotation;
				this.duration = duration;
				sideStep = sideStepDirection * math.distance(startPosition, endPosition) * SIDE_STEP;
			}
		}

		private readonly struct RollTrajectory
		{
			// Rebuild: public inside the private trajectory so a die can keep a reusable buffer.
			public readonly struct FreeFall
			{
				public float3 Gravity { get; }

				public float TimeStart { get; }

				public float TimeEnd { get; }

				public float3 PositionStart { get; }

				public float3 PositionEnd => Position(TimeEnd);

				public quaternion RotationStart { get; }

				public quaternion RotationEnd => Rotation(TimeEnd);

				public float3 VelocityStart { get; }

				public float3 VelocityEnd { get; }

				public float3 AngularVelocity { get; }

				private float Elapsed(float time)
				{
					return math.max(TimeStart, math.min(TimeEnd, time)) - TimeStart;
				}

				public float3 Position(float time)
				{
					float elapsed = Elapsed(time);
					return Gravity * (elapsed * elapsed * 0.5f) + PositionStart + VelocityStart * elapsed;
				}

				// Constant world-space spin.
				public quaternion Rotation(float time)
				{
					float speed = math.length(AngularVelocity);
					float3 axis = AngularVelocity * (1f / speed);
					float half = speed * Elapsed(time) * 0.5f;
					float sin = (float)math.sin((double)half);
					float cos = (float)math.cos((double)half);
					return math.mul(new quaternion(new float4(axis * sin, cos)), RotationStart);
				}

				// Ends when the die reaches the ground plane through the origin (normal = -gravity).
				public FreeFall(float3 gravity, float timeStart, float3 positionStart, quaternion rotationStart, float3 velocityStart, float3 angularVelocity)
				{
					Gravity = gravity;
					TimeStart = timeStart;
					PositionStart = positionStart;
					RotationStart = rotationStart;
					VelocityStart = velocityStart;
					AngularVelocity = angularVelocity;
					float3 up = -gravity * (1f / math.length(-gravity));
					float g = math.length(gravity);
					float upSpeed = math.dot(velocityStart, up);
					float height = math.dot(positionStart, up);
					float duration = (math.sqrt((height + height) * g + upSpeed * upSpeed) + upSpeed) / g;
					TimeEnd = duration + timeStart;
					VelocityEnd = velocityStart + gravity * duration;
				}
			}

			private const int BOUNCES = 32;

			// Torque factor that turns the most upward face towards the sky at every bounce.
			private const float ALIGN_TORQUE = 4f;

			private const float MIN_UP_SPEED = 0.1f;

			private readonly FreeFall[] freeFalls;

			public float Duration { get; }

			public float3 StartPosition { get; }

			public float3 EndPosition { get; }

			public quaternion EndRotation { get; }

			public Face EndFaceUp { get; }

			// First free fall that ends after the time (the first one before 0, the last one after the end).
			private FreeFall FreeFallAt(float time)
			{
				if (time < 0f)
				{
					return freeFalls[0];
				}
				for (int i = 0; i < freeFalls.Length; i++)
				{
					if (time < freeFalls[i].TimeEnd)
					{
						return freeFalls[i];
					}
				}
				return freeFalls[freeFalls.Length - 1];
			}

			public float3 Position(float time)
			{
				return FreeFallAt(time).Position(time);
			}

			public quaternion Rotation(float time)
			{
				return FreeFallAt(time).Rotation(time);
			}

			// Squared speed of the impact when a bounce happened during the last frame.
			public float? Bounced(float time, float deltaTime)
			{
				FreeFall before = FreeFallAt(time - deltaTime);
				if (before.TimeEnd < FreeFallAt(time).TimeEnd)
				{
					return math.lengthsq(before.VelocityEnd);
				}
				return null;
			}

			// Draw order per bounce: NextFloat (random part of the speed), NextFloat3Direction (its direction).
			public RollTrajectory(float3 gravity, float bounceFactor, float randomFactor, uint seed, float3 positionStart, quaternion rotationStart, float3 velocityStart, float3 angularVelocityStart)
				: this(gravity, bounceFactor, randomFactor, seed, positionStart, rotationStart, velocityStart, angularVelocityStart, new FreeFall[BOUNCES])
			{
			}

			public RollTrajectory(float3 gravity, float bounceFactor, float randomFactor, uint seed, float3 positionStart, quaternion rotationStart, float3 velocityStart, float3 angularVelocityStart, FreeFall[] buffer)
			{
				freeFalls = buffer;
				Unity.Mathematics.Random random = new Unity.Mathematics.Random(seed);
				float3 up = math.normalize(-gravity);
				Face best = Face.PY;
				float time = 0f;
				float3 position = positionStart;
				quaternion rotation = rotationStart;
				float3 velocity = velocityStart;
				float3 angularVelocity = angularVelocityStart;
				for (int i = 0; i < BOUNCES; i++)
				{
					FreeFall freeFall = new FreeFall(gravity, time, position, rotation, velocity, angularVelocity);
					buffer[i] = freeFall;
					time = freeFall.TimeEnd;
					position = freeFall.Position(time);
					rotation = freeFall.Rotation(time);
					float3 bounced = freeFall.VelocityEnd * bounceFactor;
					float3 reflected = bounced - 2f * math.dot(bounced, up) * up;
					float randomSpeed = random.NextFloat() * randomFactor * math.length(reflected);
					float3 randomVelocity = random.NextFloat3Direction() * randomSpeed;
					float3 tangent = randomVelocity - math.dot(randomVelocity, up) * up;
					velocity = reflected + tangent;
					velocity.y = math.max(velocity.y, MIN_UP_SPEED);
					Face[] faces = Face.VALUES;
					for (int f = 0; f < faces.Length; f++)
					{
						if (Alignment(best, rotation, up) < Alignment(faces[f], rotation, up))
						{
							best = faces[f];
						}
					}
					float3 bestUp = math.rotate(rotation, best.Up);
					angularVelocity = freeFall.AngularVelocity * bounceFactor + math.cross(bestUp, up) * ALIGN_TORQUE;
				}
				Duration = time;
				StartPosition = positionStart;
				EndPosition = position;
				EndRotation = rotation;
				EndFaceUp = best;
			}

			private static float Alignment(Face face, quaternion rotation, float3 up)
			{
				return math.dot(math.rotate(rotation, face.Up), up);
			}

			public static FreeFall[] NewBuffer()
			{
				return new FreeFall[BOUNCES];
			}
		}

		// Impacts softer than this (squared speed) make no sound.
		private const float MIN_BOUNCE_SOUND = 0.02f;

		[Header("Constants")]
		[SerializeField]
		private float3 gravity;

		[SerializeField]
		private float bounceFactor;

		[SerializeField]
		private float randomFactor;

		[SerializeField]
		private float3 rollVelocity;

		[SerializeField]
		private float randomRollVelocity;

		[SerializeField]
		private float randomRollAngularVelocity;

		[SerializeField]
		private float rollAltitude;

		[SerializeField]
		private float preRollInterpolationDuration;

		[Header("Visual")]
		public Transform visualHolder;

		[SerializeField]
		public Sprite icon;

		[Header("Sounds")]
		[SerializeField]
		private Sound bounceSound;

		private AudioSources audioSources;

		private InterpolationState? interpolationState;

		private RollState? rollState;

		public List<DiceFaceYields> faceYields;

		public HooverCursor hooverCursor;

		// Rebuild: free-fall storage reused by every throw of this die (a new throw replaces the old one).
		private RollTrajectory.FreeFall[] freeFallBuffer;

		public bool Idle
		{
			get
			{
				float time = Time.time;
				if (interpolationState.HasValue)
				{
					InterpolationState interpolation = interpolationState.GetValueOrDefault();
					if (interpolation.StartTime <= time && time <= interpolation.EndTime)
					{
						return false;
					}
				}
				if (rollState.HasValue)
				{
					RollState roll = rollState.GetValueOrDefault();
					if (roll.StartTime <= time)
					{
						return roll.EndTime < time;
					}
				}
				return true;
			}
		}

		public DiceFaceYields FaceYields(Face face)
		{
			return faceYields[face.Index];
		}

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			hooverCursor = GetComponent<HooverCursor>();
			enabled = false;
		}

		public void Reset()
		{
			interpolationState = null;
			rollState = null;
			enabled = false;
		}

		// Throws the die so it comes to rest on the destination with faceUp on top (the original throw, PRES only).
		public void Roll(float3 destination, Face faceUp)
		{
			Assert.AreApproximatelyEqual(destination.y, 0f, "Destination on ground");
			Unity.Mathematics.Random random = new Unity.Mathematics.Random((uint)UnityEngine.Random.Range(1, int.MaxValue));
			float3 velocity = rollVelocity + random.NextFloat3Direction() * randomRollVelocity;
			float3 angularVelocity = random.NextFloat3Direction() * randomRollAngularVelocity;
			if (freeFallBuffer == null)
			{
				freeFallBuffer = RollTrajectory.NewBuffer();
			}
			RollTrajectory trajectory = new RollTrajectory(gravity, bounceFactor, randomFactor, random.state, new float3(0f, rollAltitude, 0f), quaternion.identity, velocity, angularVelocity, freeFallBuffer);
			quaternion offsetRotation = math.mul(trajectory.EndFaceUp.Rotation, math.inverse(faceUp.Rotation));
			float3 offsetPosition = destination - trajectory.EndPosition;
			Move(trajectory.StartPosition + offsetPosition, offsetRotation, preRollInterpolationDuration);
			rollState = new RollState(trajectory, Time.time + preRollInterpolationDuration, offsetPosition, offsetRotation);
		}

		// Smooth glide (with a sideways arc) from the current local pose.
		public void Move(float3 destinationPosition, quaternion destinationRotation, float duration)
		{
			Move(destinationPosition, destinationRotation, duration, UnityEngine.Random.onUnitSphere);
		}

		private void Move(float3 destinationPosition, quaternion destinationRotation, float duration, float3 sideStepDirection)
		{
			Transform self = transform;
			float3 startPosition = self.localPosition;
			quaternion startRotation = self.localRotation;
			interpolationState = new InterpolationState(new InterpolationTrajectory(startPosition, destinationPosition, startRotation, destinationRotation, duration, sideStepDirection), Time.time);
			enabled = true;
		}

		protected void Update()
		{
			float time = Time.time;
			Transform self = transform;
			if (interpolationState.HasValue)
			{
				InterpolationState interpolation = interpolationState.GetValueOrDefault();
				if (interpolation.StartTime <= time)
				{
					self.SetLocalPositionAndRotation(interpolation.Position(time), interpolation.Rotation(time));
					if (interpolation.EndTime <= time)
					{
						interpolationState = null;
					}
				}
			}
			if (rollState.HasValue)
			{
				RollState roll = rollState.GetValueOrDefault();
				if (roll.StartTime <= time)
				{
					self.SetLocalPositionAndRotation(roll.Position(time), roll.Rotation(time));
					float? bounced = roll.Bounced(time, Time.deltaTime);
					if (bounced.HasValue && MIN_BOUNCE_SOUND <= bounced.GetValueOrDefault())
					{
						AudioSources.AllocatedSource source = audioSources.Play(bounceSound, null);
						source.Volume = bounced.GetValueOrDefault();
					}
					if (roll.EndTime <= time)
					{
						rollState = null;
					}
				}
			}
			if (!interpolationState.HasValue && !rollState.HasValue)
			{
				enabled = false;
			}
		}
	}
}
