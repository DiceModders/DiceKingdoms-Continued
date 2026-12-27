using DiceKingdoms.Game;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Figure of one combat unit (pooled). Reads its unit (written by the grid every tick) and follows it smoothly:
	// position interpolated between ticks while moving, height and facing on springs, walk/attack animations.
	public class UnitVisual : MonoBehaviour
	{
		private Unit.Id unitID;

		private CombatGrid combatGrid;

		[Header("Unit Type")]
		public Unit.Type unitType;

		[Header("Constants")]
		[SerializeField]
		private float rotationSpring;

		[SerializeField]
		private float rotationDamper;

		[SerializeField]
		private float verticalSpring;

		[SerializeField]
		private float verticalDamper;

		[Header("References")]
		[SerializeField]
		private Animator animator;

		[SerializeField]
		private ParticleSystem particlesParryPrefab;

		[SerializeField]
		private ParticleSystem particlesDiePrefab;

		[SerializeField]
		private ParticleSystem particlesConvertPrefab;

		[SerializeField]
		private TextMeshPro debug;

		[SerializeField]
		private BuildingTints buildingTints;

		[SerializeField]
		public Sprite[] icons;

		[SerializeField]
		[Header("Sounds")]
		private Sound parrySound;

		[SerializeField]
		private Sound dieSound;

		[SerializeField]
		private Sound walkSound;

		[SerializeField]
		private float walkPeriod;

		[SerializeField]
		private Sound convertSound;

		private ColoredPaperUtils coloredPaper;

		private AudioSources audioSources;

		private float nextWalkSoundTime;

		private float rotation;

		private float rotationSpeed;

		private float verticalSpeed;

		private static readonly int animatorMove = Animator.StringToHash("move");

		private static readonly int animatorAttack = Animator.StringToHash("attack");

		private static readonly int animatorAttackSpeed = Animator.StringToHash("attack-speed");

		private static readonly int animatorRun = Animator.StringToHash("run");

		private float attackAnimationDuration;

		public Unit unit;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			audioSources = AudioSources.instance;
		}

		// Particles 0.3 above the figure, under TempEffects.
		private void SpawnParticles(ParticleSystem prefab)
		{
			TempEffects tempEffects = TempEffects.Instance;
			if (prefab == null || tempEffects == null)
			{
				return;
			}
			Transform self = transform;
			self.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
			Pool.Allocate(prefab, position + self.up * 0.3f, rotation, tempEffects.transform);
		}

		private void PlaySound(Sound sound)
		{
			if (audioSources != null)
			{
				audioSources.Play(sound, transform.position);
			}
		}

		public void OnParry()
		{
			SpawnParticles(particlesParryPrefab);
			PlaySound(parrySound);
		}

		// The figure is replaced by a ragdoll pushed along the hit (impulse 0..100), tinted like the combat dead.
		public void OnDie(float3 hitDirection)
		{
			SpawnParticles(particlesDiePrefab);
			PlaySound(dieSound);
			ReplaceWithRagdoll replace = GetComponent<ReplaceWithRagdoll>();
			if (replace != null)
			{
				float strength = UnityEngine.Random.value * 100f;
				replace.CreateRagdoll(hitDirection * strength, buildingTints.deathInCombatTint);
			}
		}

		public void OnConvert()
		{
			SpawnParticles(particlesConvertPrefab);
			PlaySound(convertSound);
		}

		// The attack clip is played so that it lasts the attack.
		public void OnAttack(float duration)
		{
			if (animator != null)
			{
				animator.SetFloat(animatorAttackSpeed, attackAnimationDuration / duration);
				animator.SetTrigger(animatorAttack);
			}
		}

		public void Init(Unit.Id unitID, CombatGrid combatGrid, Unit unit)
		{
			this.unitID = unitID;
			this.combatGrid = combatGrid;
			this.unit = unit;
			if (coloredPaper != null && unit.owner != null)
			{
				coloredPaper.Owner = unit.owner;
			}
			Update();
			attackAnimationDuration = float.NaN;
			nextWalkSoundTime = 0f;
			rotation = 0f;
			rotationSpeed = 0f;
			verticalSpeed = 0f;
			if (animator != null && animator.runtimeAnimatorController != null)
			{
				AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
				for (int i = 0; i < clips.Length; i++)
				{
					if (clips[i].name == "attack")
					{
						attackAnimationDuration = clips[i].length;
					}
				}
			}
		}

		// Original: empty and never called. Rebuild: the ship calls it when a survivor's figure goes back on board, so
		// the figure stays where it is on the deck, idle (the original kept steering it with grid coordinates under
		// its new parent).
		public void LeaveGrid()
		{
			combatGrid = null;
		}

		private bool OnGrid => combatGrid != null;

		protected void Update()
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Units.Auto();
#endif
			if (!OnGrid)
			{
				if (animator != null)
				{
					animator.SetBool(animatorMove, false);
					animator.SetBool(animatorRun, false);
				}
				return;
			}
			float dt = math.max(0f, math.min(0.05f, Time.deltaTime));
			CombatGrid grid = combatGrid;
			float2 island2d;
			if (unit.state == Unit.State.MOVE)
			{
				float2 from = grid.ToIsland2D(unit.statePosition);
				float2 to = grid.ToIsland2D(unit.position);
				float t = (grid.Tick + grid.Interpolation - unit.stateEnterTick) / (float)(unit.stateExitTick - unit.stateEnterTick);
				island2d = from + (to - from) * t;
			}
			else
			{
				island2d = grid.ToIsland2D(unit.position);
			}
			Transform self = transform;
			float height = self.localPosition.y;
			float targetHeight = grid.Height(unit, island2d);
			verticalSpeed += ((targetHeight - height) * verticalSpring - verticalSpeed * verticalDamper) * dt;
			height += verticalSpeed * dt;
			int2 direction;
			bool hasDirection;
			switch (unit.state)
			{
				case Unit.State.IDLE:
					direction = default;
					hasDirection = false;
					break;
				case Unit.State.MOVE:
					direction = unit.position - unit.statePosition;
					hasDirection = true;
					break;
				case Unit.State.ATTACK:
					direction = unit.statePosition - unit.position;
					hasDirection = true;
					break;
				default:
					throw new System.ArgumentOutOfRangeException();
			}
			if (hasDirection)
			{
				Vector3 forward = self.localRotation * Vector3.forward;
				Vector3 target = grid.Direction3D(math.normalize((float2)direction));
				float angle = Vector3.Angle(forward, target);
				float sign = Vector3.Dot(Vector3.Cross(forward, target), Vector3.up) < 0f ? -1f : 1f;
				rotationSpeed += (sign * angle * rotationSpring - rotationSpeed * rotationDamper) * dt;
				rotation += rotationSpeed * dt;
			}
			self.SetLocalPositionAndRotation(new Vector3(island2d.x, height, island2d.y), Quaternion.AngleAxis(rotation, Vector3.up));
			if (unit.state == Unit.State.MOVE && nextWalkSoundTime <= Time.time)
			{
				PlaySound(walkSound);
				nextWalkSoundTime = Time.time + (UnityEngine.Random.value + 0.5f) * walkPeriod;
			}
			if (animator != null)
			{
				animator.SetBool(animatorMove, unit.state == Unit.State.MOVE);
				animator.SetBool(animatorRun, true);
			}
			if (debug != null && debug.isActiveAndEnabled)
			{
				UpdateDebug();
			}
		}

		// Development label (inactive in the prefabs).
		private void UpdateDebug()
		{
			Camera camera = Camera.main;
			if (camera != null)
			{
				debug.transform.rotation = camera.transform.rotation;
			}
			Deployment deployment = unit.deployment;
			string exit = deployment != null && deployment.Exit != null && deployment.Exit.Length > 0
				? string.Format("int2({0}, {1})", deployment.Exit[0].x, deployment.Exit[0].y)
				: "none";
			debug.text = string.Format("{0} - ID #{1}\np: {2}\ns: {3} - {4}\nt: {5} -> {6}\nd: {7}\ne: {8}",
				unit.owner != null ? unit.owner.UserName : null, unitID.value, unit.position, unit.state, unit.statePosition,
				unit.stateEnterTick, unit.stateExitTick, deployment, exit);
		}

		// One pre-rendered icon per player color, indexed by PlayerColor.Index.
		public Sprite Icon(PlayerColor color)
		{
			return icons[color.Index];
		}
	}
}
