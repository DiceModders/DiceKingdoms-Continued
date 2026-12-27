using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Network;
using JetBrains.Annotations;
using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	// Units entering one combat: a ship's attack force, a garrison or a house's inhabitants. Cell arrays are in combat
	// grid coordinates (two cells per island tile). Built on the host and sent to every client (lock-step input).
	public class Deployment
	{
		public static class Ship
		{
			// Tile in front of the ship where soldiers step on land.
			public static readonly int2 LOCAL_DEBARK = new int2(1, 0);

			public static readonly float2 LOCAL_CENTER = new float2(-0.5f, 0f);

			// Ship footprint in island tiles: water, the two front corners may also be sand.
			public static readonly (int2 position, bool acceptSand)[] LOCAL_OCCUPIED_ISLAND =
			{
				(new int2(0, 0), false),
				(new int2(-1, 0), false),
				(new int2(0, 1), true),
				(new int2(-1, 1), false),
				(new int2(0, -1), true),
				(new int2(-1, -1), false)
			};

			// Landing cells (combat grid, local to the ship transform).
			public static readonly int2[] LOCAL_DEPLOY =
			{
				new int2(-1, -1), new int2(0, -1), new int2(-1, 0), new int2(0, 0),
				new int2(-1, 1), new int2(0, 1), new int2(-1, 2), new int2(0, 2)
			};

			public static readonly int2[] LOCAL_EXIT =
			{
				new int2(-1, -1), new int2(-1, 2), new int2(-1, 0), new int2(-1, 1),
				new int2(0, -1), new int2(0, 2), new int2(0, 0), new int2(0, 1)
			};

			public static readonly int BASE_CAPACITY = LOCAL_DEPLOY.Length;

			public static readonly int2[] LOCAL_WALKABLE =
			{
				new int2(-1, -1), new int2(0, -1), new int2(-1, 0), new int2(0, 0),
				new int2(-1, 1), new int2(0, 1), new int2(-1, 2), new int2(0, 2),
				new int2(1, 0), new int2(1, 1), new int2(2, 0), new int2(2, 1),
				new int2(3, 0), new int2(3, 1)
			};

			// Tries EAST, NORTH, WEST, SOUTH at shipPosition. The debark tile is good when it is passable ground in the
			// target's connected component, or (otherwise) when it holds the same building as the target (or both hold
			// none). Bad footprint tiles: wrong ground, a building, or a tile another ship took. Keeps the first good
			// orientation, or any with fewer bad tiles; valid = good and no bad tile.
			public static GridTransform BestDebarkTransform(Island island, IslandGrid.Layer<bool> shipOccupied, IslandGrid.Layer<int2> connectedComponents, int2 shipPosition, int2 target, out bool valid)
			{
				IslandGrid grid = island.grid;
				GridTransform transform = GridTransform.IDENTITY;
				GridTransform.Orientation best = GridTransform.Orientation.EAST;
				bool bestGood = false;
				int bestBad = int.MaxValue;
				GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
				for (int i = 0; i < orientations.Length; i++)
				{
					GridTransform.Orientation orientation = orientations[i];
					transform.orientation = orientation;
					int2 debark = transform.Transform(LOCAL_DEBARK) + shipPosition;
					bool good;
					if (grid.Ground(debark).IsPassable() && connectedComponents[debark].Equals(connectedComponents[target]))
					{
						good = true;
					}
					else
					{
						Building.Id? debarkBuilding = grid.BuildingAt(debark);
						Building.Id? targetBuilding = grid.BuildingAt(target);
						if (debarkBuilding.HasValue != targetBuilding.HasValue)
						{
							good = false;
						}
						else
						{
							good = !debarkBuilding.HasValue || debarkBuilding.Value == targetBuilding.Value;
						}
					}
					int bad = 0;
					for (int j = 0; j < LOCAL_OCCUPIED_ISLAND.Length; j++)
					{
						(int2 local, bool acceptSand) = LOCAL_OCCUPIED_ISLAND[j];
						int2 position = transform.Transform(local) + shipPosition;
						GroundTile ground = grid.Ground(position);
						bool groundOk = ground == GroundTile.WATER || (acceptSand && ground == GroundTile.SAND);
						if (!groundOk || grid.BuildingAt(position).HasValue || shipOccupied[position])
						{
							bad++;
						}
					}
					if ((good && !bestGood) || bad < bestBad)
					{
						bestGood = good;
						best = orientation;
						bestBad = bad;
					}
				}
				valid = bestGood && bestBad == 0;
				return new GridTransform(shipPosition, best);
			}

			public static GridTransform? DebarkTransform(Island island, IslandGrid.Layer<bool> shipOccupied, IslandGrid.Layer<int2> connectedComponents, int2 shipPosition, int2 target)
			{
				GridTransform transform = BestDebarkTransform(island, shipOccupied, connectedComponents, shipPosition, target, out bool valid);
				return valid ? transform : (GridTransform?)null;
			}
		}

		private static readonly Action<Unit.Id[]> IgnoreLeave = _ => { };

		private NetRef<Player> OwnerRef { get; }

		public Player Owner => OwnerRef;

		public Unit.Type[] UnitTypes { get; }

		public int[] Counts { get; }

		// Landing cells, nearest to the debark cell first.
		public int2[] Deploy { get; }

		// Cells of the target building (attacks only).
		public int2[] Target { get; }

		// Cells that become land for the fight and on which walls take double melee damage.
		public int2[] Walkable { get; }

		// Ship cells the survivors return to.
		public int2[] Exit { get; }

		public Building.Id SourceBuilding { get; }

		public int[] UnDeployedCounts { get; }

		public bool Left { get; private set; }

		public Action<Unit.Id[]> OnLeave { get; set; }

		public ShipVisual ShipVisual { get; set; }

		// First type with units left to land, in UnitTypes order.
		public Unit.Type? NextUnDeployedType
		{
			get
			{
				for (int i = 0; i < UnitTypes.Length; i++)
				{
					if (UnDeployedCounts[i] > 0)
					{
						return UnitTypes[i];
					}
				}
				return null;
			}
		}

		public Deployment(Player owner, Unit.Type[] unitTypes, int[] counts, int2[] deploy, int2[] target, int2[] walkable, int2[] exit, Building.Id sourceBuilding)
		{
			OwnerRef = owner.Ref;
			UnitTypes = unitTypes;
			Counts = counts;
			UnDeployedCounts = new int[counts.Length];
			Deploy = deploy;
			Target = target;
			Walkable = walkable;
			Exit = exit;
			SourceBuilding = sourceBuilding;
			for (int i = 0; i < unitTypes.Length; i++)
			{
				UnDeployedCounts[i] = counts[i];
			}
			Left = false;
			OnLeave = IgnoreLeave;
			ShipVisual = null;
		}

		public void Reset()
		{
			for (int i = 0; i < UnitTypes.Length; i++)
			{
				UnDeployedCounts[i] = Counts[i];
			}
			Left = false;
			OnLeave = IgnoreLeave;
		}

		public void IncrementDeployed(Unit.Type unitType)
		{
			UnDeployedCounts[Array.IndexOf(UnitTypes, unitType)]--;
		}

		// Visual only: the default handler does nothing; the combat interface sails the survivors home.
		public void Leave(Unit.Id[] survivors)
		{
			Left = true;
			OnLeave?.Invoke(survivors);
		}

		// The garrison's soldiers appear on its tiles (no target, no exit).
		[CanBeNull]
		public static Deployment DefenseSoldierDeployment(Island island, Building.Id garrison, int count, Unit.Type soldierType)
		{
			Building? building = island.grid.GetBuilding(garrison);
			if (!building.HasValue)
			{
				return null;
			}
			int2[] deploy = BuildingCells(building.Value);
			return new Deployment(island.Owner, new[] { soldierType }, new[] { count }, deploy, Array.Empty<int2>(), Array.Empty<int2>(), Array.Empty<int2>(), garrison);
		}

		// One inhabitant (BuildingTypeHousing.unitType) defends its house.
		[CanBeNull]
		public static Deployment DefenseHouseDeployment(Island island, Building.Id house)
		{
			Building? building = island.grid.GetBuilding(house);
			if (!building.HasValue || !(building.Value.type is BuildingTypeHousing housing))
			{
				return null;
			}
			int2[] deploy = BuildingCells(building.Value);
			return new Deployment(island.Owner, new[] { housing.unitType }, new[] { 1 }, deploy, Array.Empty<int2>(), Array.Empty<int2>(), Array.Empty<int2>(), house);
		}

		// Null when the target is gone or no valid landing exists at shipPosition. Marks the ship footprint in
		// shipOccupied; extra landing cells are removed at random (random is a copy: the caller's state is unchanged);
		// landing cells sorted (stable) by Pathfinding distance to the debark cell.
		[CanBeNull]
		public static Deployment AttackDeployment(Player owner, Building.Id sourceDock, Island island, IslandGrid.Layer<bool> shipOccupied, IslandGrid.Layer<int2> connectedComponents, Building.Id target, int2 shipPosition, (Unit.Type soldierType, int count)[] counts, Unity.Mathematics.Random random)
		{
			Building? targetBuilding = island.grid.GetBuilding(target);
			if (!targetBuilding.HasValue)
			{
				return null;
			}
			GridTransform transform = Ship.BestDebarkTransform(island, shipOccupied, connectedComponents, shipPosition, targetBuilding.Value.transform.position, out bool valid);
			if (!valid)
			{
				return null;
			}
			for (int i = 0; i < Ship.LOCAL_OCCUPIED_ISLAND.Length; i++)
			{
				shipOccupied[transform.Transform(Ship.LOCAL_OCCUPIED_ISLAND[i].position)] = true;
			}
			List<int2> deploy = new List<int2>(Ship.LOCAL_DEPLOY.Length);
			for (int i = 0; i < Ship.LOCAL_DEPLOY.Length; i++)
			{
				deploy.Add(transform.TransformCombat(Ship.LOCAL_DEPLOY[i]));
			}
			int total = 0;
			for (int i = 0; i < counts.Length; i++)
			{
				total += counts[i].count;
			}
			while (total < deploy.Count)
			{
				deploy.RemoveAt(random.NextInt(deploy.Count));
			}
			int2[] targetCells = BuildingCells(targetBuilding.Value);
			int2[] walkable = new int2[Ship.LOCAL_WALKABLE.Length];
			for (int i = 0; i < walkable.Length; i++)
			{
				walkable[i] = transform.TransformCombat(Ship.LOCAL_WALKABLE[i]);
			}
			int2[] exit = new int2[Ship.LOCAL_EXIT.Length];
			for (int i = 0; i < exit.Length; i++)
			{
				exit[i] = transform.TransformCombat(Ship.LOCAL_EXIT[i]);
			}
			int2 debark = transform.TransformCombat(Ship.LOCAL_DEBARK);
			Unit.Type[] unitTypes = new Unit.Type[counts.Length];
			int[] unitCounts = new int[counts.Length];
			for (int i = 0; i < counts.Length; i++)
			{
				unitTypes[i] = counts[i].soldierType;
				unitCounts[i] = counts[i].count;
			}
			// Stable insertion sort = Enumerable.OrderBy (equal distances keep their list order).
			int2[] sorted = deploy.ToArray();
			for (int i = 1; i < sorted.Length; i++)
			{
				int2 cell = sorted[i];
				int key = Pathfinding.Distance(debark, cell);
				int j = i - 1;
				while (j >= 0 && Pathfinding.Distance(debark, sorted[j]) > key)
				{
					sorted[j + 1] = sorted[j];
					j--;
				}
				sorted[j + 1] = cell;
			}
			return new Deployment(owner, unitTypes, unitCounts, sorted, targetCells, walkable, exit, sourceDock);
		}

		// Building tiles in localPositions order, each as its 4 combat cells (CombatGrid.FromIsland order).
		private static int2[] BuildingCells(Building building)
		{
			int2[] local = building.type.localPositions;
			int2[] cells = new int2[local.Length * 4];
			for (int i = 0; i < local.Length; i++)
			{
				int2 tile = building.transform.Transform(local[i]);
				for (int k = 0; k < 4; k++)
				{
					cells[i * 4 + k] = new int2(tile.x * 2 + k % 2, tile.y * 2 + k / 2);
				}
			}
			return cells;
		}
	}
}
