using System;
using System.Collections.Generic;
using DiceKingdoms.Meta;
using Unity.Mathematics;
using Utility;

namespace DiceKingdoms.Game
{
	// Combat phase. ACTIVE: players plan attacks (CombatData). SYNC, host only: every island's deployments are
	// built (attacks in a shuffled order, then garrisons and houses), sent to all clients, and every client simulates
	// each attacked island; the phase ends when every island's fight was acknowledged by every client.
	public class CombatPhase : TurnPhase<CombatData, CombatIslandState>
	{
		private readonly struct AttackState
		{
			public int DefendersCount { get; }

			public AttackState(int defendersCount)
			{
				DefendersCount = defendersCount;
			}

			public AttackState WithoutDefenders(int count)
			{
				return new AttackState(DefendersCount - count);
			}
		}

		// Garrison families get their defenders in this order.
		public static Unit.Family[] familyDeployOrder = { Unit.Family.SOLDIER_RANGED, Unit.Family.SOLDIER_MELEE };

		private static readonly int2 UNSEEN = new int2(-1, -1);

		// ApplyChanges state.
		private int ended;

		private int islandsCount;

		private Action applyDone;

		private Action onIslandEnded;

		// Host scratch lists reused every turn.
		private readonly List<(int attacker, CombatData.AttackPlan plan)> attacks = new List<(int, CombatData.AttackPlan)>();

		private readonly List<(Unit.Family family, List<Building> buildings)> garrisonGroups = new List<(Unit.Family, List<Building>)>();

		private readonly Stack<int2> visitStack = new Stack<int2>();

		// As in the original: plain WATER tiles (not water rocks) next to land or a building, in Positions order.
		public static void ComputeShore(Island island, List<int2> shores)
		{
			IslandGrid grid = island.grid;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			foreach (int2 position in grid.Positions)
			{
				if (grid.Ground(position) != GroundTile.WATER)
				{
					continue;
				}
				for (int i = 0; i < orientations.Length; i++)
				{
					int2 neighbor = position + orientations[i].Direction;
					if (grid.Ground(neighbor).IsLand() || grid.BuildingAt(neighbor).HasValue)
					{
						shores.Add(position);
						break;
					}
				}
			}
		}

		// As in the original: flood fill over tiles that are passable ground, buildings or remains (4 directions). Each
		// tile gets the first position (Positions order) of its area; impassable tiles are their own area. Iterative
		// (the original recursed); the labels do not depend on the visiting order.
		public static void ComputeConnectedComponents(Island island, IslandGrid.Layer<int2> connectedComponents)
		{
			ComputeConnectedComponents(island, connectedComponents, new Stack<int2>());
		}

		private static void ComputeConnectedComponents(Island island, IslandGrid.Layer<int2> connectedComponents, Stack<int2> stack)
		{
			IslandGrid grid = island.grid;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			connectedComponents.Fill(UNSEEN);
			foreach (int2 seed in connectedComponents.Positions())
			{
				if (!connectedComponents[seed].Equals(UNSEEN))
				{
					continue;
				}
				connectedComponents[seed] = seed;
				if (!Passable(grid, seed))
				{
					continue;
				}
				stack.Clear();
				stack.Push(seed);
				while (stack.Count > 0)
				{
					int2 position = stack.Pop();
					for (int i = 0; i < orientations.Length; i++)
					{
						int2 neighbor = position + orientations[i].Direction;
						if (Passable(grid, neighbor) && connectedComponents.IsWithin(neighbor) && connectedComponents[neighbor].Equals(UNSEEN))
						{
							connectedComponents[neighbor] = seed;
							stack.Push(neighbor);
						}
					}
				}
			}
		}

		private static bool Passable(IslandGrid grid, int2 position)
		{
			return grid.Ground(position).IsPassable() || grid.BuildingAt(position).HasValue || grid.RemainsAt(position).HasValue;
		}

		// Host only. deployments[i] = the fights on island i (GameState.islands order).
		private void CreateDeployments(List<Deployment>[] deployments)
		{
			GameState.IslandCollection islands = GameState.islands;
			int count = islands.Count;
			IslandGrid.Layer<bool>[] shipOccupied = new IslandGrid.Layer<bool>[count];
			IslandGrid.Layer<int2>[] connectedComponents = new IslandGrid.Layer<int2>[count];
			List<int2>[] shores = new List<int2>[count];
			for (int i = 0; i < count; i++)
			{
				Island island = islands[i];
				deployments[i] = new List<Deployment>();
				shipOccupied[i] = new IslandGrid.Layer<bool>(island.grid.size);
				connectedComponents[i] = new IslandGrid.Layer<int2>(island.grid.size);
				shores[i] = new List<int2>();
				ComputeConnectedComponents(island, connectedComponents[i], visitStack);
				ComputeShore(island, shores[i]);
			}
			// Every plan of every island; the shuffled order decides which ship gets a contested landing spot.
			attacks.Clear();
			AttackState[] attackStates = new AttackState[count];
			for (int i = 0; i < count; i++)
			{
				Island island = islands[i];
				attackStates[i] = new AttackState(island.statistics.Storage.stored.military);
				List<CombatData.AttackPlan> plans = Data(island).State.PlannedAttacks;
				for (int j = 0; j < plans.Count; j++)
				{
					attacks.Add((i, plans[j]));
				}
			}
			GameState.random.Shuffle(attacks);
			for (int a = 0; a < attacks.Count; a++)
			{
				(int attackerIndex, CombatData.AttackPlan plan) = attacks[a];
				Island attacker = islands[attackerIndex];
				Island target = plan.island;
				int targetIndex = islands.IndexOf(target);
				List<int2> targetShores = shores[targetIndex];
				int2 shipPosition = plan.shipPosition;
				// Nearest shore tile to where the player dropped the ship first (the original's List.Sort).
				IntroSort.Sort(targetShores, shipPosition);
				CombatData attackerData = Data(attacker);
				for (int s = 0; s < targetShores.Count; s++)
				{
					(Unit.Family unitFamily, int count)[] familyCounts = plan.unitCounts;
					(Unit.Type, int)[] counts = new (Unit.Type, int)[familyCounts.Length];
					for (int c = 0; c < familyCounts.Length; c++)
					{
						counts[c] = (attackerData.SoldierFamilyUnitType(familyCounts[c].unitFamily), familyCounts[c].count);
					}
					Deployment deployment = Deployment.AttackDeployment(attacker.Owner, plan.sourceDock, target, shipOccupied[targetIndex], connectedComponents[targetIndex], plan.target, targetShores[s], counts, GameState.random);
					if (deployment != null)
					{
						deployments[targetIndex].Add(deployment);
						// Soldiers that sailed out do not defend their own island (a plan without a landing spot does).
						attackStates[attackerIndex] = attackStates[attackerIndex].WithoutDefenders(plan.UnitCount);
						break;
					}
				}
			}
			// Defenders: garrisons grouped by soldier family (ranged first), each family capped, split evenly over its
			// buildings; then one inhabitant per active house.
			for (int i = 0; i < count; i++)
			{
				Island island = islands[i];
				IslandGrid grid = island.grid;
				GroupGarrisons(grid);
				int remaining = math.min(attackStates[i].DefendersCount, Cheats.DefLimit());
				for (int g = 0; g < garrisonGroups.Count; g++)
				{
					(Unit.Family family, List<Building> buildings) = garrisonGroups[g];
					int n = math.min(remaining, FamilyUnitCap(island, family));
					if (n <= 0)
					{
						continue;
					}
					remaining -= n;
					for (int b = 0; b < buildings.Count; b++)
					{
						int share = IntMath.SplitParts(n, buildings.Count, b);
						Unit.Type type = Data(island).SoldierFamilyUnitType(family);
						deployments[i].Add(Deployment.DefenseSoldierDeployment(island, buildings[b].id, share, type));
					}
				}
				foreach (Building building in grid.Buildings)
				{
					if (building.Active && building.type is BuildingTypeHousing)
					{
						deployments[i].Add(Deployment.DefenseHouseDeployment(island, building.id));
					}
				}
			}
		}

		// Buildings.Where(garrison).GroupBy(family).OrderBy(index in familyDeployOrder): groups in first-seen order,
		// buildings in id order, then a stable sort of the groups.
		private void GroupGarrisons(IslandGrid grid)
		{
			garrisonGroups.Clear();
			foreach (Building building in grid.Buildings)
			{
				if (!building.type.garrison)
				{
					continue;
				}
				Unit.Family family = building.type is BuildingTypeSoldierFamily soldierFamily ? soldierFamily.SoldierFamily : Unit.Family.SOLDIER_MELEE;
				int index = -1;
				for (int g = 0; g < garrisonGroups.Count; g++)
				{
					if (garrisonGroups[g].family == family)
					{
						index = g;
						break;
					}
				}
				if (index < 0)
				{
					index = garrisonGroups.Count;
					garrisonGroups.Add((family, new List<Building>()));
				}
				garrisonGroups[index].buildings.Add(building);
			}
			for (int i = 1; i < garrisonGroups.Count; i++)
			{
				(Unit.Family family, List<Building> buildings) item = garrisonGroups[i];
				int key = Array.IndexOf(familyDeployOrder, item.family);
				int j = i - 1;
				while (j >= 0 && Array.IndexOf(familyDeployOrder, garrisonGroups[j].family) > key)
				{
					garrisonGroups[j + 1] = garrisonGroups[j];
					j--;
				}
				garrisonGroups[j + 1] = item;
			}
		}

		// As in the original: melee 999; other families 8 per building of that soldier family (active or not).
		public static int FamilyUnitCap(Island island, Unit.Family family)
		{
			if (family == Unit.Family.SOLDIER_MELEE)
			{
				return 999;
			}
			int cap = 0;
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type is BuildingTypeSoldierFamily soldierFamily && soldierFamily.SoldierFamily == family)
				{
					cap += 8;
				}
			}
			return cap;
		}

		// As in the original: normal phase enter (sets GameState.TurnPhase), then an immediate Sync when every island
		// already has deployments (State.Deployments.Count > 0).
		public override void Enter(bool restore = false)
		{
			base.Enter(restore);
			foreach (Island island in GameState.islands)
			{
				if (Data(island).State.Deployments.Count <= 0)
				{
					return;
				}
			}
			Sync();
		}

		public override void Reset()
		{
		}

		// As in the original (host): deployments are reused when every island already has some (restore), else created;
		// each is reset, then every island's fight is prepared; done when all islands reported their end.
		protected override void ApplyChanges(Action done)
		{
			GameState.IslandCollection islands = GameState.islands;
			islandsCount = islands.Count;
			applyDone = done;
			ended = 0;
			List<Deployment>[] deployments = new List<Deployment>[islandsCount];
			bool reuse = true;
			foreach (Island island in islands)
			{
				if (Data(island).Deployments.Count <= 0)
				{
					reuse = false;
					break;
				}
			}
			if (reuse)
			{
				for (int i = 0; i < islandsCount; i++)
				{
					deployments[i] = Data(islands[i]).State.Deployments;
				}
			}
			else
			{
				CreateDeployments(deployments);
			}
			onIslandEnded ??= OnIslandEnded;
			for (int i = 0; i < islandsCount; i++)
			{
				List<Deployment> list = deployments[i];
				for (int j = 0; j < list.Count; j++)
				{
					list[j].Reset();
				}
				Data(islands[i]).PrepareCombat(list.ToArray(), onIslandEnded);
			}
		}

		private void OnIslandEnded()
		{
			ended++;
			if (ended == islandsCount)
			{
				applyDone();
			}
		}

		// The introsort behind List<int2>.Sort(Comparison) in the original (.NET's ArraySortHelper: IntrospectiveSort,
		// IntroSort, PickPivotAndPartition, InsertionSort). Unstable: the order of equally distant
		// shore tiles (and so the landing spot) depends on this exact algorithm and on the list's previous order, so it
		// is reproduced here instead of relying on the runtime's sort. Key = squared distance to the ship position.
		internal static class IntroSort
		{
			private const int SIZE_THRESHOLD = 16;

			public static void Sort(List<int2> keys, int2 origin)
			{
				int length = keys.Count;
				if (length < 2)
				{
					return;
				}
				Sort(keys, 0, length - 1, 2 * FloorLog2PlusOne(length), origin);
			}

			private static int FloorLog2PlusOne(int n)
			{
				int result = 0;
				while (n >= 1)
				{
					result++;
					n /= 2;
				}
				return result;
			}

			private static int Compare(int2 a, int2 b, int2 origin)
			{
				return IntMath.LengthSq(origin - a).CompareTo(IntMath.LengthSq(origin - b));
			}

			private static void Sort(List<int2> keys, int lo, int hi, int depthLimit, int2 origin)
			{
				while (hi > lo)
				{
					int partitionSize = hi - lo + 1;
					if (partitionSize <= SIZE_THRESHOLD)
					{
						if (partitionSize == 1)
						{
							return;
						}
						if (partitionSize == 2)
						{
							SwapIfGreater(keys, lo, hi, origin);
							return;
						}
						if (partitionSize == 3)
						{
							SwapIfGreater(keys, lo, hi - 1, origin);
							SwapIfGreater(keys, lo, hi, origin);
							SwapIfGreater(keys, hi - 1, hi, origin);
							return;
						}
						InsertionSort(keys, lo, hi, origin);
						return;
					}
					if (depthLimit == 0)
					{
						Heapsort(keys, lo, hi, origin);
						return;
					}
					depthLimit--;
					int p = PickPivotAndPartition(keys, lo, hi, origin);
					Sort(keys, p + 1, hi, depthLimit, origin);
					hi = p - 1;
				}
			}

			private static void SwapIfGreater(List<int2> keys, int a, int b, int2 origin)
			{
				if (a != b && Compare(keys[a], keys[b], origin) > 0)
				{
					(keys[a], keys[b]) = (keys[b], keys[a]);
				}
			}

			private static void Swap(List<int2> keys, int i, int j)
			{
				if (i != j)
				{
					(keys[i], keys[j]) = (keys[j], keys[i]);
				}
			}

			private static int PickPivotAndPartition(List<int2> keys, int lo, int hi, int2 origin)
			{
				int middle = lo + (hi - lo) / 2;
				SwapIfGreater(keys, lo, middle, origin);
				SwapIfGreater(keys, lo, hi, origin);
				SwapIfGreater(keys, middle, hi, origin);
				int2 pivot = keys[middle];
				Swap(keys, middle, hi - 1);
				int left = lo;
				int right = hi - 1;
				while (left < right)
				{
					while (Compare(keys[++left], pivot, origin) < 0)
					{
					}
					while (Compare(pivot, keys[--right], origin) < 0)
					{
					}
					if (left >= right)
					{
						break;
					}
					Swap(keys, left, right);
				}
				Swap(keys, left, hi - 1);
				return left;
			}

			private static void Heapsort(List<int2> keys, int lo, int hi, int2 origin)
			{
				int n = hi - lo + 1;
				for (int i = n / 2; i >= 1; i--)
				{
					DownHeap(keys, i, n, lo, origin);
				}
				for (int i = n; i > 1; i--)
				{
					Swap(keys, lo, lo + i - 1);
					DownHeap(keys, 1, i - 1, lo, origin);
				}
			}

			private static void DownHeap(List<int2> keys, int i, int n, int lo, int2 origin)
			{
				int2 d = keys[lo + i - 1];
				while (i <= n / 2)
				{
					int child = 2 * i;
					if (child < n && Compare(keys[lo + child - 1], keys[lo + child], origin) < 0)
					{
						child++;
					}
					if (!(Compare(d, keys[lo + child - 1], origin) < 0))
					{
						break;
					}
					keys[lo + i - 1] = keys[lo + child - 1];
					i = child;
				}
				keys[lo + i - 1] = d;
			}

			private static void InsertionSort(List<int2> keys, int lo, int hi, int2 origin)
			{
				for (int i = lo; i < hi; i++)
				{
					int j = i;
					int2 t = keys[i + 1];
					while (j >= lo && Compare(t, keys[j], origin) < 0)
					{
						keys[j + 1] = keys[j];
						j--;
					}
					keys[j + 1] = t;
				}
			}
		}
	}
}
