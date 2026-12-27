using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Interface
{
	// A building's inhabitant: idles, walks short random loops on land around its home spot (3 s pauses), runs home
	// when combat starts; turns and follows the island height with springs.
	public class InhabitantVisual : MonoBehaviour
	{
		private const float SLEEP_TIME = 3f;

		private const float WANDER_RADIUS = 5f;

		private const int WANDER_POINTS = 3;

		private const float MAX_DELTA_TIME = 0.05f;

		[SerializeField]
		[Header("Constants")]
		private float rotationSpringWalk;

		[SerializeField]
		private float rotationSpringRun;

		[SerializeField]
		private float rotationDamper;

		[SerializeField]
		private float verticalSpring;

		[SerializeField]
		private float verticalDamper;

		[SerializeField]
		private float walkSpeed;

		[SerializeField]
		private float runSpeed;

		[Header("References")]
		[SerializeField]
		private Animator animator;

		private ColoredPaperUtils coloredPaper;

		private bool justSpawned;

		private Island island;

		private float2 initialPosition;

		private float3 localInitialPosition;

		private quaternion localInitialRotation;

		private bool run;

		private Queue<float2> path;

		private float sleepUntil;

		private float2 direction;

		private float rotation;

		private float rotationSpeed;

		private float verticalSpeed;

		private static readonly int animatorMove = Animator.StringToHash("move");

		private static readonly int animatorRun = Animator.StringToHash("run");

		private GameState subscribedGameState;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			run = false;
			path = new Queue<float2>();
			localInitialPosition = transform.localPosition;
			localInitialRotation = transform.localRotation;
		}

		protected void OnEnable()
		{
			justSpawned = true;
		}

		protected void OnDisable()
		{
			transform.localPosition = localInitialPosition;
			transform.localRotation = localInitialRotation;
			run = false;
			path.Clear();
			sleepUntil = 0f;
			direction = float2.zero;
			rotation = 0f;
			rotationSpeed = 0f;
			verticalSpeed = 0f;
			// Not in the original (which kept every subscription of a pooled inhabitant): unsubscribe.
			if (subscribedGameState != null)
			{
				subscribedGameState.onEnterPhase -= OnEnterPhase;
				subscribedGameState = null;
			}
		}

		protected void Update()
		{
			if (justSpawned)
			{
				justSpawned = false;
				island = GetComponentInParent<Island>();
				if (island == null)
				{
					gameObject.SetActive(false);
					return;
				}
				initialPosition = ((float3)island.grid.transform.InverseTransformPoint(transform.position)).xz;
				if (island.GameState == null)
				{
					return;
				}
				subscribedGameState = island.GameState;
				subscribedGameState.onEnterPhase += OnEnterPhase;
			}
			if (island == null)
			{
				return;
			}
			bool combat = island.GameState != null && island.GameState.TurnPhase is CombatPhase;
			run = combat;
			Transform gridTransform = island.grid.transform;
			float2 position = ((float3)gridTransform.InverseTransformPoint(transform.position)).xz;
			bool moving = false;
			if (Time.time >= sleepUntil)
			{
				if (path.Count == 0)
				{
					sleepUntil = Time.time + SLEEP_TIME;
					if (!combat)
					{
						for (int i = 0; i < WANDER_POINTS; i++)
						{
							float2 target = initialPosition + (float2)UnityEngine.Random.insideUnitCircle * WANDER_RADIUS;
							if (island.grid.Ground(new int2((int)target.x, (int)target.y)).IsLand())
							{
								path.Enqueue(target);
							}
						}
						path.Enqueue(initialPosition);
					}
				}
				else
				{
					moving = true;
					float step = Time.deltaTime * (run ? runSpeed : walkSpeed);
					while (step > 0f && path.Count > 0)
					{
						float2 target = path.Peek();
						float distance = math.distance(target, position);
						if (step <= distance)
						{
							direction = math.normalize(target - position);
							position += direction * step;
							break;
						}
						step -= distance;
						path.Dequeue();
						position = target;
					}
				}
			}
			float dt = math.clamp(Time.deltaTime, 0f, MAX_DELTA_TIME);
			Vector3 forward = transform.forward;
			Vector3 wanted = gridTransform.TransformDirection(new Vector3(direction.x, 0f, direction.y));
			Vector3 up = gridTransform.up;
			float angle = Vector3.Angle(forward, wanted);
			float sign = Vector3.Dot(Vector3.Cross(forward, wanted), up) >= 0f ? 1f : -1f;
			float spring = run ? rotationSpringRun : rotationSpringWalk;
			rotationSpeed += (spring * sign * angle - rotationSpeed * rotationDamper) * dt;
			rotation += rotationSpeed * dt;
			transform.rotation = Quaternion.AngleAxis(rotation, up);
			float y = transform.localPosition.y;
			verticalSpeed += ((island.grid.Height(position) - y) * verticalSpring - verticalSpeed * verticalDamper) * dt;
			y += verticalSpeed * dt;
			transform.position = gridTransform.TransformPoint(new Vector3(position.x, y, position.y));
			animator.SetBool(animatorMove, moving);
			animator.SetBool(animatorRun, run);
		}

		// Combat starts: walk straight home.
		private void OnEnterPhase()
		{
			if (island != null && island.GameState != null && island.GameState.TurnPhase is CombatPhase)
			{
				path.Clear();
				path.Enqueue(initialPosition);
			}
		}
	}
}
