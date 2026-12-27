using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using Utility;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Ship figure. The dock's own ship stays in place; an attack uses a pooled copy that hides the dock ship
	// ("replace"), sails along a water route to the landing spot (ease in/out), lowers its ramp (deploy, on sand or
	// water), and later sails back with the survivors and disappears, showing the dock ship again.
	public class ShipVisual : MonoBehaviour
	{
		private readonly struct Sailing
		{
			public readonly struct Trajectory
			{
				public readonly struct Point
				{
					public readonly float3 position;

					public readonly quaternion rotation;

					public Point(float3 position, quaternion rotation)
					{
						this.position = position;
						this.rotation = rotation;
					}

					public static Point Interpolate(Point a, Point b, float t)
					{
						return new Point(a.position + (b.position - a.position) * t, math.slerp(a.rotation, b.rotation, t));
					}
				}

				private readonly Point[] points;

				// Normalised arc length of every point (0 .. 1).
				private readonly float[] times;

				public Point this[float t]
				{
					get
					{
						int index = System.Array.BinarySearch(times, t);
						if (index >= 0)
						{
							return points[index];
						}
						index = ~index;
						if (index < 1)
						{
							return points[0];
						}
						if (index >= points.Length)
						{
							return points[points.Length - 1];
						}
						float local = (t - times[index - 1]) / (times[index] - times[index - 1]);
						return Point.Interpolate(points[index - 1], points[index], local);
					}
				}

				// Points face along the route (first: start rotation, last: end rotation); every segment counts its
				// length + 0.0001.
				public Trajectory(float3[] positions, quaternion startRotation, quaternion endRotation)
				{
					int count = positions.Length;
					points = new Point[count];
					times = new float[count];
					float total = 0f;
					for (int i = 0; i < count; i++)
					{
						if (i > 0)
						{
							total += math.distance(positions[i - 1], positions[i]) + 0.0001f;
						}
						quaternion rotation;
						if (i == 0)
						{
							rotation = startRotation;
						}
						else if (i == count - 1)
						{
							rotation = endRotation;
						}
						else
						{
							float3 delta = positions[i] - positions[i - 1];
							rotation = quaternion.LookRotation(delta * (1f / math.length(delta)), math.up());
						}
						points[i] = new Point(positions[i], rotation);
						times[i] = total;
					}
					for (int i = 0; i < count; i++)
					{
						times[i] /= total;
					}
				}
			}

			private readonly Trajectory trajectory;

			private readonly float startTime;

			private readonly float endTime;

			public readonly bool emptyAtArrival;

			public readonly bool arriveOnSand;

			// Smoothstep of the elapsed fraction.
			private float T
			{
				get
				{
					float now = Time.time;
					if (endTime <= now)
					{
						return 1f;
					}
					if (now <= startTime)
					{
						return 0f;
					}
					float t = math.saturate((now - startTime) / (endTime - startTime));
					return t * -2f * t * t + t * 3f * t;
				}
			}

			public bool Arrived => endTime <= Time.time;

			public float EndTime => endTime;

			public Sailing(Trajectory trajectory, float startTime, float endTime, bool emptyAtArrival, bool arriveOnSand)
			{
				this.trajectory = trajectory;
				this.startTime = startTime;
				this.endTime = endTime;
				this.emptyAtArrival = emptyAtArrival;
				this.arriveOnSand = arriveOnSand;
			}

			// The trajectory follows the ship's centre; the pivot is LOCAL_CENTER behind it.
			public void Apply(Transform transform)
			{
				Trajectory.Point point = trajectory[T];
				float3 center = math.rotate(point.rotation, Deployment.Ship.LOCAL_CENTER.X0Y());
				transform.SetPositionAndRotation(point.position - center, point.rotation);
			}
		}

		[Header("Objects")]
		[SerializeField]
		private Transform unitVisualsHolder;

		[SerializeField]
		private Animator animator;

		[SerializeField]
		private ParticleSystem[] particles;

		[SerializeField]
		private GameObject hideParent;

		[SerializeField]
		[Header("Sounds")]
		private Sound sailSound;

		[SerializeField]
		private float sailSoundPeriod;

		[SerializeField]
		private Sound deploySound;

		private ColoredPaperUtils coloredPaper;

		private AudioSources audioSources;

		private List<UnitVisual> unitVisuals;

		private float3 positionAtDock;

		private quaternion rotationAtDock;

		private float nextSailSoundTime;

		private Sailing? sailing;

		private ShipVisual replaced;

		private ShipVisual replacedBy;

		private static readonly int animatorDeploy = Animator.StringToHash("deploy");

		private static readonly int animatorSand = Animator.StringToHash("sand");

		private static readonly int animatorMove = Animator.StringToHash("move");

		private Collider[] colliders;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			unitVisuals = new List<UnitVisual>();
			audioSources = AudioSources.instance;
			colliders = GetComponentsInChildren<Collider>();
		}

		protected void OnEnable()
		{
			if (animator != null)
			{
				animator.SetBool(animatorDeploy, false);
				animator.Play("right-retract-land", -1, 1f);
			}
		}

		protected void OnDisable()
		{
			for (int i = 0; i < unitVisuals.Count; i++)
			{
				if (unitVisuals[i] != null)
				{
					Pool.Free(unitVisuals[i]);
				}
			}
			unitVisuals.Clear();
			positionAtDock = float3.zero;
			rotationAtDock = quaternion.identity;
			sailing = null;
			nextSailSoundTime = 0f;
			if (replaced != null)
			{
				replaced.StopReplaceBy();
				Assert.IsNull(replaced);
			}
			if (replacedBy != null)
			{
				StopReplaceBy();
			}
		}

		protected void Update()
		{
			if (!sailing.HasValue)
			{
				return;
			}
			Sailing value = sailing.GetValueOrDefault();
			value.Apply(transform);
			bool moving = !value.Arrived;
			if (animator != null)
			{
				animator.SetBool(animatorMove, moving);
			}
			if (moving)
			{
				SetDeploy(false, false);
				float now = Time.time;
				if (nextSailSoundTime <= now)
				{
					nextSailSoundTime = (UnityEngine.Random.value + 1f) * sailSoundPeriod + now;
					PlaySound(sailSound);
				}
				return;
			}
			sailing = null;
			for (int i = 0; i < particles.Length; i++)
			{
				particles[i].Stop();
			}
			if (!value.emptyAtArrival)
			{
				SetDeploy(true, value.arriveOnSand);
			}
			else
			{
				SetDeploy(false, false);
				Pool.Free(this);
			}
		}

		// Ramp down (on sand or water) / up, with its sound on change.
		private void SetDeploy(bool value, bool sand)
		{
			if (animator == null || animator.GetBool(animatorDeploy) == value)
			{
				return;
			}
			animator.SetBool(animatorDeploy, value);
			animator.SetBool(animatorSand, sand);
			PlaySound(deploySound);
		}

		private void PlaySound(Sound sound)
		{
			if (audioSources != null)
			{
				audioSources.Play(sound, transform.position);
			}
		}

		// A figure standing on deck cell combatPosition (ship-local combat cell), coloured like the ship.
		public void AddUnitVisual(int2 combatPosition, UnitVisual unitVisualPrefab)
		{
			UnitVisual visual = Pool.Allocate(unitVisualPrefab, unitVisualsHolder);
			visual.LeaveGrid();
			visual.transform.SetLocalPositionAndRotation(new Vector3((combatPosition.x + 0.5f) * 0.5f, 0f, (combatPosition.y + 0.5f) * 0.5f), Quaternion.identity);
			if (visual.ColoredPaper != null)
			{
				visual.ColoredPaper.CopyFrom(coloredPaper);
			}
			unitVisuals.Add(visual);
		}

		// A survivor's figure comes back on board where it stands.
		public void AddUnitVisual(UnitVisual unitVisual)
		{
			unitVisual.LeaveGrid();
			unitVisual.transform.parent = unitVisualsHolder;
			unitVisuals.Add(unitVisual);
		}

		// The figure nearest to a landing soldier leaves the deck (it becomes that soldier).
		public UnitVisual RemoveClosestUnitVisual(float3 position)
		{
			UnitVisual closest = null;
			float best = float.PositiveInfinity;
			for (int i = 0; i < unitVisuals.Count; i++)
			{
				float distance = math.distancesq(position, unitVisuals[i].transform.position);
				if (distance < best)
				{
					closest = unitVisuals[i];
					best = distance;
				}
			}
			if (closest != null)
			{
				unitVisuals.Remove(closest);
			}
			return closest;
		}

		private void StartReplace(ShipVisual replaced)
		{
			Assert.IsNull(this.replaced);
			replaced.StartReplaceBy(this);
			Assert.IsNotNull(this.replaced);
		}

		private void StartReplaceBy(ShipVisual replacedBy)
		{
			Assert.IsNull(this.replacedBy);
			this.replacedBy = replacedBy;
			replacedBy.replaced = this;
			if (hideParent != null)
			{
				hideParent.SetActive(false);
			}
			Assert.IsNotNull(this.replacedBy);
		}

		private void StopReplace()
		{
			Assert.IsNotNull(replaced);
			replaced.StopReplaceBy();
			Assert.IsNull(replaced);
		}

		private void StopReplaceBy()
		{
			Assert.IsNotNull(replacedBy);
			replacedBy.replaced = null;
			replacedBy = null;
			if (hideParent != null)
			{
				hideParent.SetActive(true);
			}
			Assert.IsNull(replacedBy);
		}

		// As in the original. Rotations look along the forward vectors; the route runs between the ship centres (pivot +
		// rotated LOCAL_CENTER), at the destination's height. duration <= 0: placed at once.
		private void SailTo(float3 destinationPosition, float3 destinationForward, float duration, bool arriveOnSand, bool emptyAtArrival)
		{
			float startTime = Time.time;
			float endTime = startTime + duration;
			Transform self = transform;
			quaternion startRotation = quaternion.LookRotation(self.forward, math.up());
			quaternion endRotation = quaternion.LookRotation(destinationForward, math.up());
			float3 center = Deployment.Ship.LOCAL_CENTER.X0Y();
			float3 startPosition = (float3)self.position + math.rotate(startRotation, center);
			float3 endPosition = destinationPosition + math.rotate(endRotation, center);
			for (int i = 0; i < particles.Length; i++)
			{
				particles[i].gameObject.SetActive(true);
				particles[i].Play();
			}
			float3[] positions = null;
			if (duration > 0f)
			{
				Vector3[] route = ShipPathfinding.FindPath(startPosition, endPosition);
				if (route != null)
				{
					positions = new float3[route.Length];
					for (int i = 0; i < route.Length; i++)
					{
						positions[i] = new float3(route[i].x, endPosition.y, route[i].z);
					}
				}
			}
			positions ??= new[] { startPosition, endPosition };
			sailing = new Sailing(new Sailing.Trajectory(positions, startRotation, endRotation), startTime, endTime, emptyAtArrival, arriveOnSand);
			if (duration <= 0f)
			{
				Update();
			}
		}

		public void SailAttack(ShipVisual replacedShip, float3 destinationPosition, float3 destinationForward, float duration, bool arriveOnSand)
		{
			StartReplace(replacedShip);
			replacedShip.transform.GetPositionAndRotation(out Vector3 dockPosition, out Quaternion dockRotation);
			positionAtDock = dockPosition;
			rotationAtDock = dockRotation;
			SailTo(destinationPosition, destinationForward, duration, arriveOnSand, false);
		}

		public void SailBack(float duration)
		{
			SailTo(positionAtDock, math.rotate(rotationAtDock, new float3(0f, 0f, 1f)), duration, true, true);
		}

		// Highest point of the ship's colliders under (x, z) (world), cast down from 10 over 20 units.
		public float? Height(float2 position)
		{
			Ray ray = new Ray(new Vector3(position.x, 10f, position.y), Vector3.down);
			float? height = null;
			for (int i = 0; i < colliders.Length; i++)
			{
				if (colliders[i].Raycast(ray, out RaycastHit hit, 20f) && (!height.HasValue || height.GetValueOrDefault() < hit.point.y))
				{
					height = hit.point.y;
				}
			}
			return height;
		}
	}
}
