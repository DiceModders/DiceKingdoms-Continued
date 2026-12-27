using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using DiceKingdoms.Network;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Game
{
	// Per-island resource storage and learnt technologies (lock-step). Synced to clients as Statistics.SyncData.
	public class Statistics : IslandSyncedBehaviour<Statistics.SyncData>
	{
		public struct SyncData
		{
			public ResourceStorage storage;

			public Technology[] technologies;
		}

		[Header("References")]
		public Island island;

		[SerializeField]
		private Technologies technologies;

		// The original kept this in an XOR-obfuscated EncryptedStorage (local anti-memory-edit only, never on the wire).
		private ResourceStorage storage;

		private readonly List<Technology> learntTechnologies = new List<Technology>();

		// Rebuild: raised after every storage change (resource HUD); not part of the original.
		[NonSerialized]
		public Action onStorageChanged;

		public ResourceStorage Storage
		{
			get => storage;
			set
			{
				storage = value;
				StorageChanged();
			}
		}

		public ReadOnlyCollection<Technology> LearntTechnologies { get; private set; }

		public TechTree TechTree => technologies.TechTree(island.Skins.Civilization);

		protected override SyncData Data => new SyncData { storage = storage, technologies = learntTechnologies.ToArray() };

		// 1 + every learnt ShipCapacityTechnology's addedFactor, times the base ship capacity.
		public int ShipCapacity
		{
			get
			{
				int factor = 1;
				for (int i = 0; i < learntTechnologies.Count; i++)
				{
					if (learntTechnologies[i] is ShipCapacityTechnology shipCapacity)
					{
						factor += shipCapacity.addedFactor;
					}
				}
				return factor * Deployment.Ship.BASE_CAPACITY;
			}
		}

		// 1 + every learnt TradeEfficiencyTechnology's addedFactor (multiplies market purchases).
		public int TradeFactor
		{
			get
			{
				int factor = 1;
				for (int i = 0; i < learntTechnologies.Count; i++)
				{
					if (learntTechnologies[i] is TradeEfficiencyTechnology tradeEfficiency)
					{
						factor += tradeEfficiency.addedFactor;
					}
				}
				return factor;
			}
		}

		protected void Awake()
		{
			storage = new ResourceStorage(ResourceAmount.ZERO, ResourceAmount.ZERO);
			LearntTechnologies = learntTechnologies.AsReadOnly();
		}

		// Stored amounts are clamped down to the new capacity.
		public void SetCapacity(ResourceAmount capacity)
		{
			storage = storage.WithCapacity(capacity);
			StorageChanged();
		}

		// Gains above capacity are lost: stored = sum - max(0, sum - capacity), wrapping int math as in the original.
		public void AddResource(ResourceAmount resourceAmount)
		{
			UnityEngine.Assertions.Assert.IsTrue(resourceAmount >= ResourceAmount.ZERO, "resourceAmount >= 0");
			ResourceAmount sum = resourceAmount + storage.stored;
			ResourceAmount overflow = ResourceAmount.Max(ResourceAmount.ZERO, sum - storage.capacity);
			storage = new ResourceStorage(sum - overflow, storage.capacity);
			StorageChanged();
		}

		public bool HasResource(ResourceAmount resourceAmount)
		{
			return resourceAmount <= storage.stored;
		}

		// No clamp at 0 (callers check HasResource first; the asserts only log).
		public void RemoveResource(ResourceAmount resourceAmount)
		{
			UnityEngine.Assertions.Assert.IsTrue(resourceAmount >= ResourceAmount.ZERO, "resourceAmount >= 0");
			UnityEngine.Assertions.Assert.IsTrue(resourceAmount <= storage.stored, "resourceAmount <= stored");
			storage = new ResourceStorage(storage.stored - resourceAmount, storage.capacity);
			StorageChanged();
		}

		// Replaces the stored amounts without clamping.
		public void SetStored(ResourceAmount stored)
		{
			storage = new ResourceStorage(stored, storage.capacity);
			StorageChanged();
		}

		public void LearnTechnology(Technology technology)
		{
			if (!IsTechnologyLearnable(technology))
			{
				return;
			}
			learntTechnologies.Add(technology);
			technology.OnLearn(island);
		}

		public bool IsTechnologyLearnt(Technology technology)
		{
			return learntTechnologies.Contains(technology);
		}

		// Not learnt yet, allowed by the demo rule, and either no dependencies in this civilization's tree or any one learnt.
		public bool IsTechnologyLearnable(Technology technology)
		{
			if (learntTechnologies.Contains(technology))
			{
				return false;
			}
			if (SteamworksInit.IsSteamAndDemo && (int)technology.name != 5)
			{
				return false;
			}
			Technology[] dependencies = TechTree.GetDependencies(technology);
			if (dependencies.Length == 0)
			{
				return true;
			}
			for (int i = 0; i < dependencies.Length; i++)
			{
				if (learntTechnologies.Contains(dependencies[i]))
				{
					return true;
				}
			}
			return false;
		}

		public bool IsTechnologyDemoLocked(Technology technology)
		{
			return SteamworksInit.IsSteamAndDemo && (int)technology.name != 5;
		}

		protected override void StoreSnapshot(SnapshotStore.Key key, SyncData data)
		{
			island.GameState.snapshotStore.StoreStatistics(key, data);
		}

		// Whole state replaced; OnLearn effects are not replayed (their results arrive with the grid sync).
		public override void ApplySync(SyncData data)
		{
			storage = data.storage;
			learntTechnologies.Clear();
			learntTechnologies.AddRange(data.technologies);
			StorageChanged();
		}

		// Rebuild: lets the HUD refresh on change instead of reading the storage every frame.
		private void StorageChanged()
		{
			onStorageChanged?.Invoke();
		}
	}
}
