using System;
using System.Collections;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// HUD counter of one resource: stored / capacity (capacity 999 = no limit shown, 0 = counters hidden) and the
	// "+gain" of the running harvest. Outside the harvest phase it shows the island's storage; during the harvest the
	// harvest screen drives it (Gain, Increment as each icon arrives).
	// Rebuild: refreshed on Statistics.onStorageChanged / phase enter / rejoin instead of reading the storage every
	// frame (same values whenever the original would show them).
	public class ResourceStorageInterface : MonoBehaviour
	{
		// Capacity value meaning "unlimited" (no capacity counter).
		private const int NO_CAPACITY = 999;

		[SerializeField]
		[Header("References")]
		private ColorPalette colorPalette;

		[SerializeField]
		private Resource resource;

		[SerializeField]
		private Counter counterStored;

		[SerializeField]
		private Counter counterCapacity;

		[SerializeField]
		private Counter counterGain;

		[SerializeField]
		private Image icon;

		[SerializeField]
		private Ripple ripple;

		[SerializeField]
		private RectTransform counters;

		[Header("Sounds")]
		private Sound incrementSound;

		private Interface @interface;

		private Statistics boundStatistics;

		private GameState boundGameState;

		private Action onChanged;

		private static readonly Func<int, StructuredText> renderGain = v => new StructuredText($"+{v}");

		public Resource Resource => resource;

		public int Stored
		{
			get
			{
				return counterStored.TargetValue.GetValueOrDefault();
			}
			set
			{
				counterStored.TargetValue = value;
			}
		}

		public int Capacity
		{
			get
			{
				return counterCapacity.TargetValue ?? NO_CAPACITY;
			}
			set
			{
				counters.gameObject.SetActive(value != 0);
				counterCapacity.TargetValue = value == NO_CAPACITY ? (int?)null : value;
			}
		}

		public int? Gain
		{
			get
			{
				return counterGain.TargetValue;
			}
			set
			{
				counterGain.TargetValue = value;
			}
		}

		public Image Icon => icon;

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			counterGain.Color = colorPalette.Texture.GetPixel(1, 2);
			counterGain.render = renderGain;
			onChanged = Refresh;
		}

		protected void OnEnable()
		{
			if (!TryBind())
			{
				StartCoroutine(BindWhenIslandKnown());
			}
		}

		protected void OnDisable()
		{
			if (boundGameState != null)
			{
				boundGameState.onRejoin -= onChanged;
				boundGameState.onEnterPhase -= onChanged;
				boundGameState = null;
			}
			if (boundStatistics != null)
			{
				boundStatistics.onStorageChanged -= onChanged;
				boundStatistics = null;
			}
		}

		private IEnumerator BindWhenIslandKnown()
		{
			while (!TryBind())
			{
				yield return null;
			}
		}

		private bool TryBind()
		{
			if (@interface == null || @interface.GameState == null || @interface.Island == null)
			{
				return false;
			}
			boundGameState = @interface.GameState;
			boundGameState.onRejoin += onChanged;
			boundGameState.onEnterPhase += onChanged;
			boundStatistics = @interface.Island.statistics;
			boundStatistics.onStorageChanged += onChanged;
			Refresh();
			return true;
		}

		// Original Update: the island's values unless the harvest phase is running (its screen animates them).
		private void Refresh()
		{
			if (boundGameState == null || boundGameState.TurnPhase is HarvestPhase)
			{
				return;
			}
			SetValuesFromIsland();
		}

		private void SetValuesFromIsland()
		{
			ResourceStorage storage = @interface.Island.statistics.Storage;
			Stored = storage.stored[resource];
			int capacity = storage.capacity[resource];
			counters.gameObject.SetActive(capacity != 0);
			counterCapacity.TargetValue = capacity == NO_CAPACITY ? (int?)null : capacity;
			counterGain.TargetValue = null;
		}

		// One harvested icon arrived: stored +amount up to the capacity (with a ripple), gain -amount (not below 0).
		public void Increment(int amount)
		{
			int stored = counterStored.TargetValue.GetValueOrDefault();
			int capacity = Capacity;
			if (stored < capacity)
			{
				Stored = Math.Min(stored + amount, capacity);
				ripple.Emit();
			}
			int? gain = counterGain.TargetValue;
			if (gain.HasValue)
			{
				counterGain.TargetValue = Math.Max(gain.GetValueOrDefault() - amount, 0);
			}
		}
	}
}
