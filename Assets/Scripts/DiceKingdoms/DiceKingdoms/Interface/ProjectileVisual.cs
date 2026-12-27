using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Flying arrow / fireball (pooled). Ballistic curve with linear drag, solved so that it starts `length` ahead of
	// the shooter and lands on the target at the projectile's end tick; time = combat ticks (Tick + Interpolation).
	// Arrows that hit the ground stay stuck in it until more than 256 projectile visuals are enabled.
	public class ProjectileVisual : MonoBehaviour
	{
		public Projectile.Type type;

		[Header("References")]
		[SerializeField]
		private TrailRenderer trailRendererOpt;

		[Header("Constants")]
		[SerializeField]
		private double gravity;

		[SerializeField]
		private double friction;

		[SerializeField]
		private float length;

		[Header("Sounds")]
		[SerializeField]
		private Sound shootSound;

		[SerializeField]
		private Sound soundGroundImpact;

		[SerializeField]
		private Sound soundWaterImpact;

		[Header("Particles")]
		[SerializeField]
		private ParticleSystem impactParticlesPrefab;

		private ColoredPaperUtils coloredPaper;

		private AudioSources audioSources;

		private CombatGrid combatGrid;

		private float3 startPosition;

		private float3 endPosition;

		private int startTick;

		private int endTick;

		private double3 exponentialFactor;

		private static int enabledCount;

		private const int MAX_ENABLED_COUNT = 256;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			audioSources = AudioSources.instance;
		}

		protected void OnEnable()
		{
			enabledCount++;
		}

		protected void OnDisable()
		{
			enabledCount--;
		}

		// As in the original. p(t) = start + (F (1 - e^(-k t)) + (0, -g t, 0)) / k, with F chosen so that p(ticks) = end
		// (the deltas are taken in the parent's space, the positions in world space, as in the original).
		public void SetTrajectory(float3 localStartPosition, float3 localEndPosition, int ticks, CombatGrid combatGrid)
		{
			float3 delta = localEndPosition - localStartPosition;
			float3 start = localStartPosition + delta * (1f / math.sqrt(math.dot(delta, delta))) * length;
			Transform parent = transform.parent;
			startPosition = parent.TransformPoint(start);
			endPosition = parent.TransformPoint(localEndPosition);
			startTick = combatGrid.Tick;
			this.combatGrid = combatGrid;
			endTick = combatGrid.Tick + ticks;
			double k = friction;
			double denominator = 1.0 - System.Math.Exp(-k * ticks);
			exponentialFactor = new double3(
				((localEndPosition.x - start.x) * k + 0.0) / denominator,
				((localEndPosition.y - start.y) * k + ticks * gravity) / denominator,
				((localEndPosition.z - start.z) * k + 0.0) / denominator);
			UpdatePosition();
			if (audioSources != null)
			{
				audioSources.Play(shootSound, (Vector3)startPosition);
			}
			if (trailRendererOpt != null)
			{
				trailRendererOpt.Clear();
			}
		}

		private void UpdatePosition()
		{
			CombatGrid grid = combatGrid;
			if (grid == null)
			{
				return;
			}
			float tick = math.max(startTick, math.min(endTick, grid.Tick + grid.Interpolation));
			float elapsed = tick - startTick;
			double t = elapsed;
			double k = friction;
			double decay = System.Math.Exp(-k * t);
			double rise = 1.0 - decay;
			double inverseK = 1.0 / k;
			double3 factor = exponentialFactor;
			Vector3 position = new Vector3(
				(float)((factor.x * rise + t * 0.0) * inverseK + startPosition.x),
				(float)((factor.y * rise + t * -gravity) * inverseK + startPosition.y),
				(float)((factor.z * rise + t * 0.0) * inverseK + startPosition.z));
			Vector3 velocity = new Vector3(
				(float)(factor.x * decay + 0.0 / k),
				(float)(factor.y * decay + -gravity / k),
				(float)(factor.z * decay + 0.0 / k));
			Transform self = transform;
			self.position = position;
			self.rotation = Quaternion.FromToRotation(self.forward, velocity) * self.rotation;
		}

		protected void Update()
		{
			UpdatePosition();
			if (combatGrid != null && endTick <= combatGrid.Tick && enabledCount > MAX_ENABLED_COUNT - 1)
			{
				Pool.Free(this);
			}
		}

		// Landing: impact sound (water / ground) and particles. True = the visual can go (water, or a fireball);
		// arrows stay stuck in the ground.
		public bool HitGround(GroundTile tile)
		{
			if (audioSources != null)
			{
				audioSources.Play(tile == GroundTile.WATER ? soundWaterImpact : soundGroundImpact, (Vector3)endPosition);
			}
			TempEffects tempEffects = TempEffects.Instance;
			if (impactParticlesPrefab != null && tempEffects != null)
			{
				Pool.Allocate(impactParticlesPrefab, transform.position, Quaternion.identity, tempEffects.transform);
			}
			return tile == GroundTile.WATER || type == Projectile.Type.FIREBALL;
		}
	}
}
