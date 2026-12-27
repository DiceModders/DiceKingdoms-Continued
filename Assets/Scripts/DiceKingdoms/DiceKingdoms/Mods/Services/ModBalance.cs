using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Mods
{
	/// <summary>Resources as the game counts them; a null field keeps the value below (ModCore <c>ResourceChange</c>).</summary>
	public sealed class ResourceChange
	{
		public int? Food, Wood, Stone, Gold, Hammer, Culture, Military, Disaster;

		public int? this[int resource]
		{
			get
			{
				switch (resource)
				{
					case 0: return Food;
					case 1: return Wood;
					case 2: return Stone;
					case 3: return Gold;
					case 4: return Hammer;
					case 5: return Culture;
					case 6: return Military;
					case 7: return Disaster;
					default: return null;
				}
			}
			set
			{
				switch (resource)
				{
					case 0: Food = value; break;
					case 1: Wood = value; break;
					case 2: Stone = value; break;
					case 3: Gold = value; break;
					case 4: Hammer = value; break;
					case 5: Culture = value; break;
					case 6: Military = value; break;
					case 7: Disaster = value; break;
				}
			}
		}
	}

	/// <summary>What is changed on a building type; null keeps the value below (ModCore <c>BuildingChange</c>).</summary>
	public sealed class BuildingChange
	{
		public ResourceChange Cost, StorageCapacity, PillageReward, RemainsReward;
		public int? Health, TowerRange, TowerPeriod;
	}

	/// <summary>A building type's own game values (before any layer).</summary>
	public readonly struct BuildingValues
	{
		public readonly ResourceAmount StorageCapacity, Cost, PillageReward, RemainsReward;
		public readonly int Health;
		public readonly Opt<BuildingType.Tower> Tower;

		public BuildingValues(BuildingType type)
		{
			StorageCapacity = type.storageCapacity;
			Cost = type.cost;
			PillageReward = type.pillageReward;
			RemainsReward = type.remainsReward;
			Health = type.health;
			Tower = type.tower;
		}

		public bool IsTower => Tower.hasValue;

		internal void WriteTo(BuildingType type)
		{
			type.storageCapacity = StorageCapacity;
			type.cost = Cost;
			type.pillageReward = PillageReward;
			type.remainsReward = RemainsReward;
			type.health = Health;
			type.tower = Tower;
		}
	}

	/// <summary>One mod's building / technology changes behind its gate (ModCore <c>BalanceMod</c>).</summary>
	public sealed class BalanceLayer
	{
		internal readonly Dictionary<int, BuildingChange> Buildings = new Dictionary<int, BuildingChange>();
		internal readonly Dictionary<int, ResourceChange> TechCosts = new Dictionary<int, ResourceChange>();
		internal int Version;

		internal BalanceLayer(EveryoneHasGate gate, int priority)
		{
			Gate = gate;
			Priority = priority;
		}

		public EveryoneHasGate Gate { get; }

		public string Key => Gate.Rule.Key;

		public int Priority { get; }

		public BalanceLayer Set(BuildingTypeName building, BuildingChange change)
		{
			if (change == null) throw new ArgumentNullException(nameof(change));
			return ModBalance.Later(this, () => Buildings[(int)building] = change);
		}

		public BalanceLayer SetCost(TechnologyName technology, ResourceChange cost)
		{
			if (cost == null) throw new ArgumentNullException(nameof(cost));
			return ModBalance.Later(this, () => TechCosts[(int)technology] = cost);
		}

		public BalanceLayer ClearAll() => ModBalance.Later(this, () =>
		{
			Buildings.Clear();
			TechCosts.Clear();
		});
	}

	/// <summary>
	/// Building and technology values changed IN PLACE on the shared BuildingType / Technology objects (one per type for every player), lock-step
	/// identical to ModCore 1.3.1 <c>GameBalance</c>: whenever the active set or a layer changes (rule, switch, members, match
	/// start / end, game data loaded) the game's values are put back and every active layer is applied again, lowest priority first (equal priority by
	/// key, ordinal). Fields: cost, storage capacity, pillage and remains rewards (each resource &gt;= 0), health (&gt;= 1), tower range / period
	/// (towers only, &gt;= 1); technology cost (&gt;= 0). Nothing changes during a match (a change made then waits for its end). With no active layer
	/// nothing is ever written. The game's values are put back when the application quits (the editor keeps ScriptableObject changes).
	/// </summary>
	public static class ModBalance
	{
		private static readonly List<BalanceLayer> layers = new List<BalanceLayer>();
		private static readonly List<BalanceLayer> active = new List<BalanceLayer>();
		private static readonly List<Action> pending = new List<Action>();
		private static readonly Comparison<BalanceLayer> compare = (a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : string.CompareOrdinal(a.Key, b.Key);
		private static BuildingTypes buildingTypes;
		private static Technology[] technologies;
		private static BuildingValues[] originalBuildings;
		private static ResourceAmount[] originalTechCosts;
		private static bool applied; // something is written now
		private static ulong appliedMask;
		private static long appliedVersion;
		private static bool subscribed;

		public static IReadOnlyList<BalanceLayer> Layers => layers;

		/// <summary>The game's building list (null before the game data has loaded).</summary>
		public static BuildingTypes BuildingTypesAsset => Assets() ? buildingTypes : null;

		/// <summary>A layer behind an existing gate (e.g. <see cref="KnownRules.LobbyRulesSet.Balance"/>).</summary>
		public static BalanceLayer Register(EveryoneHasGate gate, int priority = 0)
		{
			if (gate == null) throw new ArgumentNullException(nameof(gate));
			for (int i = 0; i < layers.Count; i++)
				if (layers[i].Gate == gate) return layers[i];
			if (layers.Count >= 63) throw new InvalidOperationException("At most 63 balance layers.");
			BalanceLayer layer = new BalanceLayer(gate, priority);
			layers.Add(layer);
			if (!subscribed)
			{
				subscribed = true;
				ModGates.Recompute += Recompute;
				ModHost.WhenGameDataLoaded(Recompute);
				ModMatch.Ended += ApplyPending;
				ModMatch.Reset += ApplyPending;
				Application.quitting += RestoreOriginals;
			}
			Recompute();
			return layer;
		}

		/// <summary>A building type's own game values, or null before the game data has loaded.</summary>
		public static BuildingValues? DefaultBuilding(BuildingTypeName name)
		{
			if (!Assets()) return null;
			BuildingType[] types = buildingTypes.Types;
			for (int i = 0; i < types.Length; i++)
				if (types[i] != null && types[i].name == name) return originalBuildings[i];
			return null;
		}

		/// <summary>A technology's own game cost, or null.</summary>
		public static ResourceAmount? DefaultTechnologyCost(TechnologyName name)
		{
			if (!Assets()) return null;
			for (int i = 0; i < technologies.Length; i++)
				if (technologies[i].name == name) return originalTechCosts[i];
			return null;
		}

		internal static BalanceLayer Later(BalanceLayer layer, Action change)
		{
			if (ModLobby.MatchRunning)
			{
				pending.Add(change);
				return layer;
			}
			change();
			layer.Version++;
			Recompute();
			return layer;
		}

		/// <summary>Puts the game's values back and applies the active layers, if the active set or a layer changed since the last time.</summary>
		public static void Recompute()
		{
			if (layers.Count == 0 || !Assets()) return;
			ulong mask = 0;
			long version = 0;
			for (int i = 0; i < layers.Count; i++)
			{
				if (!layers[i].Gate.Active) continue;
				mask |= 1UL << i;
				version += layers[i].Version + 1;
			}
			if (mask == appliedMask && version == appliedVersion) return;
			appliedMask = mask;
			appliedVersion = version;
			try { Apply(mask); }
			catch (Exception e) { Debug.LogError("[Mods] balance: could not apply building / technology values: " + e); }
		}

		private static void Apply(ulong mask)
		{
			RestoreOriginals();
			active.Clear();
			for (int i = 0; i < layers.Count; i++)
				if ((mask & (1UL << i)) != 0 && (layers[i].Buildings.Count > 0 || layers[i].TechCosts.Count > 0)) active.Add(layers[i]);
			if (active.Count == 0) return;
			active.Sort(compare);
			applied = true;
			BuildingType[] types = buildingTypes.Types;
			for (int t = 0; t < types.Length; t++)
			{
				BuildingType type = types[t];
				if (type == null) continue;
				for (int i = 0; i < active.Count; i++)
				{
					if (!active[i].Buildings.TryGetValue((int)type.name, out BuildingChange c)) continue;
					type.cost = Res(type.cost, c.Cost);
					type.storageCapacity = Res(type.storageCapacity, c.StorageCapacity);
					type.pillageReward = Res(type.pillageReward, c.PillageReward);
					type.remainsReward = Res(type.remainsReward, c.RemainsReward);
					if (c.Health is int h) type.health = Math.Max(1, h);
					if (type.tower.hasValue)
					{
						Opt<BuildingType.Tower> tower = type.tower;
						if (c.TowerRange is int tr) tower.value.range = Math.Max(1, tr);
						if (c.TowerPeriod is int tp) tower.value.period = Math.Max(1, tp);
						type.tower = tower;
					}
				}
			}
			for (int t = 0; t < technologies.Length; t++)
			{
				Technology technology = technologies[t];
				for (int i = 0; i < active.Count; i++)
					if (active[i].TechCosts.TryGetValue((int)technology.name, out ResourceChange c))
						technology.cost = Res(technology.cost, c);
			}
			DevLog.Info($"[Mods] balance: {active.Count} layer(s) applied.");
		}

		private static ResourceAmount Res(ResourceAmount value, ResourceChange change)
		{
			if (change == null) return value;
			for (int r = 0; r < 8; r++)
				if (change[r] is int x) value[(Resource)r] = Math.Max(0, x);
			return value;
		}

		private static void RestoreOriginals()
		{
			if (!applied || originalBuildings == null) return;
			applied = false;
			BuildingType[] types = buildingTypes.Types;
			for (int i = 0; i < types.Length; i++)
				if (types[i] != null) originalBuildings[i].WriteTo(types[i]);
			for (int i = 0; i < technologies.Length; i++)
				technologies[i].cost = originalTechCosts[i];
		}

		/// <summary>Finds the game's building and technology lists once and keeps their own values.</summary>
		private static bool Assets()
		{
			if (originalBuildings != null) return true;
			if (!ModHost.IsGameDataLoaded) return false;
			BuildingTypes[] lists = Resources.FindObjectsOfTypeAll<BuildingTypes>();
			Technologies[] trees = Resources.FindObjectsOfTypeAll<Technologies>();
			if (lists.Length == 0 || trees.Length == 0 || lists[0].Types == null) return false;
			buildingTypes = lists[0];
			// every technology through the game's own lookup (ModCore: Technologies.Get for every TechnologyName)
			List<Technology> found = new List<Technology>();
			foreach (TechnologyName n in Enum.GetValues(typeof(TechnologyName)))
			{
				try
				{
					Technology t = trees[0].Get(n);
					if (t != null) found.Add(t);
				}
				catch (ArgumentException) { /* a name without a technology */ }
			}
			technologies = found.ToArray();
			originalTechCosts = new ResourceAmount[technologies.Length];
			for (int i = 0; i < technologies.Length; i++) originalTechCosts[i] = technologies[i].cost;
			BuildingType[] types = buildingTypes.Types;
			BuildingValues[] values = new BuildingValues[types.Length];
			for (int i = 0; i < types.Length; i++)
				if (types[i] != null) values[i] = new BuildingValues(types[i]);
			originalBuildings = values;
			return true;
		}

		private static void ApplyPending()
		{
			if (pending.Count == 0 || ModLobby.MatchRunning) return;
			for (int i = 0; i < pending.Count; i++)
			{
				try { pending[i](); }
				catch (Exception e) { Debug.LogError("[Mods] balance: deferred change failed: " + e); }
			}
			pending.Clear();
			for (int i = 0; i < layers.Count; i++) layers[i].Version++;
			Recompute();
		}
	}
}
