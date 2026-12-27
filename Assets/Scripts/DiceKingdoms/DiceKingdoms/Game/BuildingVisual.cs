using System.Collections.Generic;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Game
{
	// Pooled model of one building: owner colour, state tint, destroyed look (sinking remains, particles), fires.
	public class BuildingVisual : MonoBehaviour
	{
		private readonly struct ApplyLaterState
		{
			public Building Building { get; }

			public IslandGrid Grid { get; }

			public float Time { get; }

			public ApplyLaterState(Building building, IslandGrid grid, float time)
			{
				Building = building;
				Grid = grid;
				Time = time;
			}
		}

		// Remains sink to -0.3 - 0.2 * (Manhattan distance to land, max 4), averaged over the footprint; damped 0.2 s.
		private const float SINK_BASE = -0.3f;

		private const float SINK_PER_DISTANCE = 0.2f;

		private const int SINK_SEARCH = 3;

		private const float SINK_SMOOTH_TIME = 0.2f;

		private const int DESTROY_PARTICLES_PER_TILE = 30;

		private const int HIT_PARTICLES = 10;

		private const int PLACE_PARTICLES_PER_TILE = 5;

		private const float RAGDOLL_RANDOM_IMPULSE = 5f;

		private const float RAGDOLL_BACK_IMPULSE = 4f;

		[Header("Materials")]
		[SerializeField]
		private BuildingTints buildingTints;

		[Header("Sounds")]
		[SerializeField]
		private Sound hitSound;

		[SerializeField]
		private Sound fireSound;

		[SerializeField]
		[Header("Objects")]
		private Transform firesHolder;

		[SerializeField]
		private Transform visual;

		[SerializeField]
		private Transform damagedVisual;

		[SerializeField]
		private List<GameObject> onlyEnableWhenActive;

		[SerializeField]
		[Header("References")]
		private ParticleSystem placeParticlesPrefab;

		[SerializeField]
		public Sprite[] icons;

		[SerializeField]
		private ParticleSystem damageParticles;

		[SerializeField]
		private ParticleSystem remainsParticles;

		private ColoredPaperUtils coloredPaper;

		private AudioSources audioSources;

		private AudioSources.AllocatedSource? fireAudioSource;

		private Vector3 damagedBasePosition;

		private float damagedAltitude;

		private float damagedAltitudeSpeed;

		private float damagedAltitudeTarget;

		private ApplyLaterState? applyLaterState;

		private float? freeLater;

		private static readonly List<InhabitantVisual> inhabitantBuffer = new List<InhabitantVisual>();

		private static readonly List<Renderer> rendererBuffer = new List<Renderer>();

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected virtual void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			audioSources = AudioSources.instance;
			UnityEngine.Assertions.Assert.IsNotNull(audioSources);
			fireAudioSource = null;
			damagedBasePosition = damagedVisual.localPosition;
			SetFires(0f);
		}

		protected void OnDisable()
		{
			applyLaterState = null;
			freeLater = null;
		}

		// Sinks the remains towards their target; applies a delayed state; frees a delayed-free visual.
		protected void Update()
		{
			if (damagedAltitude != damagedAltitudeTarget || damagedAltitudeSpeed != 0f)
			{
				damagedAltitude = Mathf.SmoothDamp(damagedAltitude, damagedAltitudeTarget, ref damagedAltitudeSpeed, SINK_SMOOTH_TIME, float.PositiveInfinity, Time.deltaTime);
				damagedVisual.localPosition = damagedBasePosition + Vector3.up * damagedAltitude;
			}
			if (applyLaterState.HasValue)
			{
				ApplyLaterState state = applyLaterState.GetValueOrDefault();
				if (state.Time <= Time.time)
				{
					Apply(state.Building, state.Grid);
				}
			}
			if (freeLater.HasValue && freeLater.GetValueOrDefault() <= Time.time)
			{
				Pool.Free(this);
			}
		}

		public void ApplyLater(Building building, IslandGrid grid, float delay)
		{
			applyLaterState = new ApplyLaterState(building, grid, Time.time + delay);
		}

		public void FreeLater(float delay)
		{
			freeLater = Time.time + delay;
		}

		// Runs a pending delayed apply / free at once.
		public void ApplyNow()
		{
			if (applyLaterState.HasValue)
			{
				ApplyLaterState state = applyLaterState.GetValueOrDefault();
				Apply(state.Building, state.Grid);
			}
			if (freeLater.HasValue)
			{
				Pool.Free(this);
			}
		}

		// Places the model on the grid and shows the building's state.
		public virtual void Apply(Building building, IslandGrid grid, bool preview = false)
		{
			applyLaterState = null;
			building.transform.Apply(transform, grid.transform);
			BuildingType type = building.type;
			int size = type.localPositions.Length;
			SetHealth((float)building.health / type.health, size);
			UpdateDamagedAltitude(building, grid);
			ColoredPaperUtils.TintColors tint;
			if (building.health < 1)
			{
				tint = buildingTints.burntTint;
			}
			else if (building.affectedByDisaster is Starvation)
			{
				tint = buildingTints.hungryTint;
			}
			else if (building.affectedByDisaster == null)
			{
				tint = ColoredPaperUtils.TintColors.DEFAULT;
			}
			else
			{
				tint = buildingTints.sickTint;
			}
			bool active = building.Active;
			if (!active && !preview)
			{
				// Inhabitants of an inactive building fall as ragdolls (random impulse from the grid's visual RNG).
				GetComponentsInChildren(inhabitantBuffer);
				for (int i = 0; i < inhabitantBuffer.Count; i++)
				{
					InhabitantVisual inhabitant = inhabitantBuffer[i];
					if (!inhabitant.isActiveAndEnabled || !inhabitant.TryGetComponent(out ReplaceWithRagdoll ragdoll))
					{
						continue;
					}
					float3 impulse = grid.random.NextFloat3() * RAGDOLL_RANDOM_IMPULSE - (float3)inhabitant.transform.forward * RAGDOLL_BACK_IMPULSE;
					ragdoll.CreateRagdoll(impulse, tint);
				}
				inhabitantBuffer.Clear();
			}
			bool showActive = active && !preview;
			for (int i = 0; i < onlyEnableWhenActive.Count; i++)
			{
				onlyEnableWhenActive[i].SetActive(showActive);
			}
			// The original throws here for an island without owner (menu/test islands); the rebuild keeps the palette.
			Player owner = grid.island.Owner;
			if ((object)owner != null)
			{
				coloredPaper.PlayerColor = owner.Color; // islands keep their colours with anonymous attacks (only the attackers' ships / units go grey)
			}
			coloredPaper.Tint(tint);
		}

		// Destroyed (health <= 0): visual off, damaged copy on; the first time also the destruction particles.
		public void SetHealth(float health, int size)
		{
			visual.gameObject.SetActive(health > 0f);
			if (!damagedVisual.gameObject.activeSelf && health <= 0f)
			{
				damageParticles.gameObject.SetActive(true);
				damageParticles.Emit(size * DESTROY_PARTICLES_PER_TILE);
				remainsParticles.gameObject.SetActive(true);
			}
			damagedVisual.gameObject.SetActive(health <= 0f);
			SetFires(health);
		}

		private void UpdateDamagedAltitude(Building building, IslandGrid grid)
		{
			if (building.health < 1)
			{
				float sum = 0f;
				int count = 0;
				foreach (int2 position in building.Positions())
				{
					sum += SINK_BASE - CoastDistance(grid, position) * SINK_PER_DISTANCE;
					count++;
				}
				damagedAltitudeTarget = sum / count;
			}
			else
			{
				damagedAltitudeSpeed = 0f;
				damagedAltitudeTarget = 0f;
				damagedAltitude = 0f;
				damagedVisual.localPosition = damagedBasePosition;
			}
		}

		// Manhattan distance to the nearest land tile, 4 when none within 3.
		private static int CoastDistance(IslandGrid grid, int2 position)
		{
			if (grid.Ground(position).IsLand())
			{
				return 0;
			}
			for (int r = 1; r <= SINK_SEARCH; r++)
			{
				for (int a = -r; a < 0; a++)
				{
					if (grid.Ground(position + new int2(r + a, -a)).IsLand() || grid.Ground(position + new int2(-a, -r - a)).IsLand() || grid.Ground(position + new int2(-a - r, a)).IsLand() || grid.Ground(position + new int2(a, a + r)).IsLand())
					{
						return r;
					}
				}
			}
			return SINK_SEARCH + 1;
		}

		// Number of burning fires = (1 - health) * children; random fires are lit / put out to reach it. Fire sound
		// volume follows the share burning.
		private void SetFires(float health)
		{
			int count = firesHolder.childCount;
			int target = 0;
			if (health > 0f)
			{
				target = math.clamp((int)((1f - health) * count), 0, count);
			}
			if (target > 0)
			{
				if (!fireAudioSource.HasValue || !fireAudioSource.GetValueOrDefault().IsActive)
				{
					fireAudioSource = audioSources.Play(fireSound, transform.position);
				}
				if (fireAudioSource.HasValue)
				{
					AudioSources.AllocatedSource source = fireAudioSource.GetValueOrDefault();
					source.Volume = (float)target / count;
				}
			}
			else if (fireAudioSource.HasValue)
			{
				fireAudioSource.GetValueOrDefault().Stop();
				fireAudioSource = null;
			}
			int burning = 0;
			for (int i = 0; i < count; i++)
			{
				if (firesHolder.GetChild(i).gameObject.activeSelf)
				{
					burning++;
				}
			}
			for (; burning < target; burning++)
			{
				int pick = UnityEngine.Random.Range(0, count - burning);
				for (int i = 0; i < count; i++)
				{
					GameObject fire = firesHolder.GetChild(i).gameObject;
					if (fire.activeSelf)
					{
						continue;
					}
					if (pick == 0)
					{
						fire.SetActive(true);
						break;
					}
					pick--;
				}
			}
			for (; burning > target; burning--)
			{
				int pick = UnityEngine.Random.Range(0, burning);
				for (int i = 0; i < count; i++)
				{
					GameObject fire = firesHolder.GetChild(i).gameObject;
					if (!fire.activeSelf)
					{
						continue;
					}
					if (pick == 0)
					{
						fire.SetActive(false);
						break;
					}
					pick--;
				}
			}
		}

		public void OnHit()
		{
			audioSources.Play(hitSound, transform.position);
			damageParticles.gameObject.SetActive(true);
			damageParticles.Emit(HIT_PARTICLES);
		}

		// Construction dust over the model's footprint (renderers except inhabitants and particles).
		public void OnPlace(Building target)
		{
			if (TempEffects.Instance == null)
			{
				return;
			}
			ParticleSystem particles = Pool.Allocate(placeParticlesPrefab, TempEffects.Instance.transform);
			ParticleSystem.ShapeModule shape = particles.shape;
			Bounds bounds = new Bounds(transform.position, Vector3.zero);
			GetComponentsInChildren(rendererBuffer);
			for (int i = 0; i < rendererBuffer.Count; i++)
			{
				Renderer renderer = rendererBuffer[i];
				if (renderer.GetComponentInParent<InhabitantVisual>() != null || renderer.GetComponentInParent<ParticleSystem>() != null)
				{
					continue;
				}
				bounds.Encapsulate(renderer.bounds);
			}
			rendererBuffer.Clear();
			bounds.center = new Vector3(bounds.center.x, 0f, bounds.center.z);
			shape.position = bounds.center;
			shape.scale = new Vector3(bounds.extents.x, bounds.extents.z, 1f);
			ParticleSystem.EmissionModule emission = particles.emission;
			ParticleSystem.Burst burst = emission.GetBurst(0);
			burst.count = target.type.localPositions.Length * PLACE_PARTICLES_PER_TILE;
			emission.SetBurst(0, burst);
		}

		// One pre-rendered icon per player color, indexed by PlayerColor.Index.
		public Sprite Icon(PlayerColor color)
		{
			return icons[color.Index];
		}
	}
}
