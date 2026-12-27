using System;
using System.Collections;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface.Particles;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using Utility;
using Utility.UI;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Clean-tile tool of the build bar: yield tooltip at the pointer on the local player's island, click -> onUse(tile).
	// The clean itself is BuildData.CleanTile; PlayCleanVisual plays the sound, smoke and the resource particles.
	public class CleanTileTool : MonoBehaviour
	{
		// Resources plus "random" picks (lava) that become wood / stone / disaster points by tile position.
		public struct YieldAmount : IEquatable<YieldAmount>
		{
			public ResourceAmount resources;

			public int random;

			public static readonly YieldAmount ZERO = default;

			public int Total => resources.Total + random;

			public bool Equals(YieldAmount other)
			{
				return resources.Equals(other.resources) && random == other.random;
			}

			public override bool Equals(object obj)
			{
				return obj is YieldAmount other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(resources, random);
			}

			public static bool operator ==(YieldAmount left, YieldAmount right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(YieldAmount left, YieldAmount right)
			{
				return !left.Equals(right);
			}

			public static YieldAmount operator +(YieldAmount left, YieldAmount right)
			{
				return new YieldAmount { resources = left.resources + right.resources, random = unchecked(left.random + right.random) };
			}

			public static YieldAmount operator *(int left, YieldAmount right)
			{
				return new YieldAmount { resources = left * right.resources, random = unchecked(right.random * left) };
			}

			// Lock-step. Unity.Mathematics.Random.CreateFromIndex(y * 128 + x): WangHash(index + 62) as the seed (the
			// constructor advances the xorshift32 state once), then one NextInt(3) per pick: 0 wood, 1 stone, 2 disaster.
			public readonly ResourceAmount Resolve(int2 position)
			{
				ResourceAmount result = resources;
				if (random <= 0)
				{
					return result;
				}
				uint state = unchecked((uint)(position.y * 128 + position.x) + 62u);
				state = state ^ 61u ^ (state >> 16);
				state = unchecked(state * 9u);
				state ^= state >> 4;
				state = unchecked(state * 0x27d4eb2du);
				state ^= state >> 15;
				state = NextState(state);
				for (int i = 0; i < random; i++)
				{
					uint current = state;
					state = NextState(state);
					switch ((int)(((ulong)current * 3UL) >> 32))
					{
						case 0:
							result.wood = unchecked(result.wood + 1);
							break;
						case 1:
							result.stone = unchecked(result.stone + 1);
							break;
						default:
							result.disaster = unchecked(result.disaster + 1);
							break;
					}
				}
				return result;
			}

			private static uint NextState(uint state)
			{
				state ^= state << 13;
				state ^= state >> 17;
				state ^= state << 5;
				return state;
			}
		}

		// Seconds between two resource particles of one clean.
		private const float PARTICLE_DELAY = 0.1f;

		private static readonly Resource[] Resources = (Resource[])Enum.GetValues(typeof(Resource));

		[Header("References")]
		[SerializeField]
		private TilePointer tilePointer;

		[SerializeField]
		private ResourceParticle resourceParticlePrefab;

		[SerializeField]
		private ParticleSystem smokeParticlesPrefab;

		[SerializeField]
		private ToolTip yieldToolTip;

		[SerializeField]
		private CursorVariation cleanTileCursor;

		[Header("Sounds")]
		[SerializeField]
		private Sound treeSound;

		[SerializeField]
		private Sound rockSound;

		[SerializeField]
		private Sound scorchedEarthSound;

		[SerializeField]
		private Sound repairSound;

		[Header("Events")]
		[SerializeField]
		private UnityEvent<int2> onUse;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference useAction;

		private AudioSources audioSources;

		private CursorHelper.Override? cursorOverride;

		// Rebuild: cached input callback; the tooltip text is rebuilt only when the shown yield changes.
		private Action<InputAction.CallbackContext> inputUse;

		private YieldAmount? shownYield;

		private bool tooltipActive;

		// Tile yield: nature yield (x2 with Double Clean Tile) plus the remains' reward; random picks unresolved.
		public YieldAmount Yield(Island island, int2 position)
		{
			IslandGrid grid = island.grid;
			YieldAmount yield = BuildData.NatureYields(grid.GetNature(position));
			if (BuildData.HasDoubleCleanTile(island.statistics))
			{
				yield = 2 * yield;
			}
			Building.Id? remainsId = grid.RemainsAt(position);
			if (remainsId.HasValue)
			{
				Building? remains = grid.GetRemains(remainsId.GetValueOrDefault());
				if (remains.HasValue)
				{
					yield.resources = remains.GetValueOrDefault().type.remainsReward + yield.resources;
				}
			}
			return yield;
		}

		private YieldAmount Yield(TilePointer.Selection selection)
		{
			return Yield(selection.island, selection.position);
		}

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			inputUse = InputUse;
		}

		protected void Update()
		{
			TilePointer.Selection? selection = tilePointer.selection;
			YieldAmount yield = YieldAmount.ZERO;
			if (selection.HasValue && selection.GetValueOrDefault().island.Owner == Player.LocalPlayer)
			{
				yield = Yield(selection.GetValueOrDefault());
			}
			int total = yield.Total;
			tilePointer.CurrentStyle = total >= 1 ? TilePointer.Style.VALID : TilePointer.Style.INVALID;
			bool show = total > 0;
			if (show != tooltipActive)
			{
				tooltipActive = show;
				yieldToolTip.gameObject.SetActive(show);
			}
			if (show)
			{
				if (!shownYield.HasValue || shownYield.GetValueOrDefault() != yield)
				{
					shownYield = yield;
					StructuredText.Builder builder = new StructuredText.Builder();
					builder.Add($"{yield.resources}");
					for (int i = 0; i < yield.random; i++)
					{
						builder.Add($"?");
					}
					yieldToolTip.Text = builder.Build();
				}
				Mouse mouse = Mouse.current;
				if (mouse != null)
				{
					float2 pointer = mouse.position.ReadValue();
					yieldToolTip.SetScreenPosition(new float2(math.round(pointer.x), math.round(pointer.y) + 27f));
				}
			}
			if (!selection.HasValue)
			{
				EndCursorOverride();
			}
			else if (!cursorOverride.HasValue)
			{
				cursorOverride = CursorHelper.StartOverride(cleanTileCursor, 0f);
			}
		}

		private void InputUse(InputAction.CallbackContext context)
		{
			TilePointer.Selection? selection = tilePointer.selection;
			if (!selection.HasValue)
			{
				return;
			}
			TilePointer.Selection value = selection.GetValueOrDefault();
			if (value.island.Owner != Player.LocalPlayer)
			{
				return;
			}
			if (Yield(value).Total > 0)
			{
				onUse.Invoke(value.position);
			}
		}

		private void Use(TilePointer.Selection selection)
		{
			onUse.Invoke(selection.position);
		}

		// Sound by nature (tree, rock, scorched earth / lava, else the repair sound), smoke, then one particle per
		// gained resource point.
		public void PlayCleanVisual(Island island, int2 position, NatureTile? natureTile, ResourceAmount yield)
		{
			Sound sound = repairSound;
			if (natureTile.HasValue)
			{
				switch (natureTile.GetValueOrDefault())
				{
					case NatureTile.TREE:
						sound = treeSound;
						break;
					case NatureTile.ROCK:
						sound = rockSound;
						break;
					case NatureTile.SCORCHED_EARTH:
					case NatureTile.LAVA:
						sound = scorchedEarthSound;
						break;
				}
			}
			IslandGrid grid = island.grid;
			Vector3 world = TileWorldPosition(grid, position);
			audioSources.Play(sound, world);
			TempEffects effects = TempEffects.Instance;
			if (effects == null)
			{
				return;
			}
			Pool.Allocate(smokeParticlesPrefab, world, Quaternion.identity, effects.transform);
			effects.StartCoroutine(YieldAnimation(yield, position, grid));
		}

		private static Vector3 TileWorldPosition(IslandGrid grid, int2 position)
		{
			return grid.transform.TransformPoint(new Vector3(position.x + 0.5f, 0f, position.y + 0.5f));
		}

		// The particle order is shuffled with the island's own random (grid.random), as in the original: on the host this
		// advances the random that also rolls that island's dice.
		private IEnumerator YieldAnimation(ResourceAmount yield, int2 position, IslandGrid grid)
		{
			WaitForSeconds delay = new WaitForSeconds(PARTICLE_DELAY);
			List<Resource> list = new List<Resource>();
			for (int r = 0; r < Resources.Length; r++)
			{
				Resource resource = Resources[r];
				int count = yield[resource];
				for (int i = 0; i < count; i++)
				{
					list.Add(resource);
				}
			}
			grid.random.Shuffle(list);
			for (int i = 0; i < list.Count; i++)
			{
				Resource resource = list[i];
				TempEffects effects = TempEffects.Instance;
				if (effects == null || grid == null)
				{
					yield break;
				}
				ResourceParticle particle = Pool.Allocate(resourceParticlePrefab, TileWorldPosition(grid, position), Quaternion.identity, effects.transform);
				particle.Resource = resource;
				particle.IsForLocalPlayer = resource == Resource.DISASTER;
				yield return delay;
			}
		}

		protected void OnEnable()
		{
			useAction.action.performed += inputUse;
		}

		private void OnDisable()
		{
			tilePointer.CurrentStyle = TilePointer.Style.NEUTRAL;
			useAction.action.performed -= inputUse;
			EndCursorOverride();
			if (tooltipActive)
			{
				tooltipActive = false;
				yieldToolTip.gameObject.SetActive(false);
			}
		}

		private void EndCursorOverride()
		{
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.Value);
				cursorOverride = null;
			}
		}
	}
}
