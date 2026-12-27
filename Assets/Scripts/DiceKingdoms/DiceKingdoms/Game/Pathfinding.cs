using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using Utility.Collections;

namespace DiceKingdoms.Game
{
	// Combat pathfinding on a player's movement layer (lock-step, integer only). Runs inside the Burst PathfindingJob.
	// Same rules, costs and tie order as the original: every machine must find the same path.
	[StructLayout((LayoutKind)0, Size = 1)]
	public readonly struct Pathfinding
	{
		private readonly struct Edge
		{
			public readonly int2 end;

			public readonly int length;

			public Edge(int2 end, int length)
			{
				this.end = end;
				this.length = length;
			}
		}

		private const int STRAIGHT_LENGTH = 3;

		private const int DIAGONAL_LENGTH = 4;

		// Node expansions after which MoveTowards gives up (the original logs "early exit").
		// Built-in mods: a match can raise it (CombatGrid.PathExpansionLimit, passed in by the PathfindingJob).
		public const int MAX_EXPANSIONS = 4000;

		// Initial capacity of the open list (the original's fixed heap size).
		private const int HEAP_CAPACITY = 4096;

		// 3 * max(|dx|,|dy|) + min(|dx|,|dy|): octile distance with straight 3 and diagonal 4.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static int Distance(int2 from, int2 to)
		{
			int dx = math.abs(to.x - from.x);
			int dy = math.abs(to.y - from.y);
			return math.max(dx, dy) * STRAIGHT_LENGTH + math.min(dx, dy);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int2 Direction(int orientation)
		{
			// Orientation.VALUES order: EAST, NORTH, WEST, SOUTH.
			switch (orientation)
			{
				case 0: return new int2(1, 0);
				case 1: return new int2(0, 1);
				case 2: return new int2(-1, 0);
				default: return new int2(0, -1);
			}
		}

		// Labels every tile with the first (row-major) position of its 4-connected passable/breakable area; impassable
		// tiles get their own position. Unseen marker (-1, -1).
		public static void UpdateConnectedComponents(CombatGrid.MovementLayer movementLayer)
		{
			IslandGrid.Layer<CombatGrid.MovementTile> movement = movementLayer.movement;
			IslandGrid.Layer<int2> components = movementLayer.connectedComponents;
			int2 unseen = new int2(-1, -1);
			components.Fill(unseen);
			int2 size = movement.Size;
			CombatGrid.MovementTile[] tiles = movement.Contents;
			int2[] labels = components.Contents;
			NativeList<int2> stack = new NativeList<int2>(64, Allocator.Temp);
			for (int y = 0; y < size.y; y++)
			{
				for (int x = 0; x < size.x; x++)
				{
					int index = y * size.x + x;
					if (!labels[index].Equals(unseen))
					{
						continue;
					}
					int2 component = new int2(x, y);
					if (tiles[index].type == CombatGrid.MovementTile.Type.IMPASSABLE)
					{
						labels[index] = component;
						continue;
					}
					stack.Clear();
					stack.Add(component);
					while (stack.Length > 0)
					{
						int2 position = stack[stack.Length - 1];
						stack.RemoveAt(stack.Length - 1);
						labels[position.y * size.x + position.x] = component;
						for (int o = 0; o < 4; o++)
						{
							int2 next = position + Direction(o);
							// Outside the layer reads as default (0, 0), which counts as seen.
							if ((uint)next.x >= (uint)size.x || (uint)next.y >= (uint)size.y)
							{
								continue;
							}
							int nextIndex = next.y * size.x + next.x;
							if (labels[nextIndex].Equals(unseen) && tiles[nextIndex].type != CombatGrid.MovementTile.Type.IMPASSABLE)
							{
								stack.Add(next);
							}
						}
					}
				}
			}
			stack.Dispose();
		}

		// A* from start toward end; returns the first step, or null when start == end, no neighbour of start is in end's
		// connected component, the open list runs empty, or more than maxExpansions (game: MAX_EXPANSIONS) nodes were expanded.
		public static int2? MoveTowards(CombatGrid.UnsafeMovementLayer movementLayer, int2 start, int2 end, int maxExpansions = MAX_EXPANSIONS)
		{
			if (start.x == end.x && start.y == end.y)
			{
				return null;
			}
			int2 endComponent = movementLayer.connectedComponents[end];
			bool reachable = false;
			for (int o = 0; o < 4; o++)
			{
				int2 component = movementLayer.connectedComponents[start + Direction(o)];
				if (component.x == endComponent.x && component.y == endComponent.y)
				{
					reachable = true;
					break;
				}
			}
			if (!reachable)
			{
				return null;
			}
			int2 size = movementLayer.movement.Size;
			NativeBinaryHeap<int2> open = new NativeBinaryHeap<int2>(HEAP_CAPACITY, Allocator.Temp);
			// cost -1 = no value (the original's Opt<int> layer).
			CombatGrid.UnsafeLayer<int> costs = new CombatGrid.UnsafeLayer<int>(size, Allocator.Temp);
			costs.Fill(-1);
			CombatGrid.UnsafeLayer<int2> parents = new CombatGrid.UnsafeLayer<int2>(size, Allocator.Temp);
			CombatGrid.UnsafeLayer<bool> closed = new CombatGrid.UnsafeLayer<bool>(size, Allocator.Temp);
			UnsafeList<Edge> edges = new UnsafeList<Edge>(8, Allocator.Temp);
			costs[start] = 0;
			open.Enqueue(start, 0);
			int2? result = null;
			int expansions = 0;
			while (open.Count > 0)
			{
				if (expansions > maxExpansions)
				{
					Debug.Log("early exit");
					break;
				}
				int2 current = open.Dequeue();
				if (closed[current])
				{
					continue;
				}
				closed[current] = true;
				if (current.x == end.x && current.y == end.y)
				{
					while (true)
					{
						int2 parent = parents[current];
						if (parent.x == start.x && parent.y == start.y)
						{
							break;
						}
						current = parent;
					}
					result = current;
					break;
				}
				ComputeEdges(current, movementLayer.movement, ref edges);
				int currentCost = costs[current];
				for (int i = 0; i < edges.Length; i++)
				{
					Edge edge = edges[i];
					int cost = currentCost + edge.length;
					int existing = costs[edge.end];
					if (existing >= 0 && cost >= existing)
					{
						continue;
					}
					open.Enqueue(edge.end, Distance(edge.end, end) + cost);
					costs[edge.end] = cost;
					parents[edge.end] = current;
				}
				expansions++;
			}
			edges.Dispose();
			closed.Dispose();
			parents.Dispose();
			costs.Dispose();
			open.Dispose();
			return result;
		}

		// Diagonals first (y = -1, 1 outer; x = -1, 1 inner), only when both straight neighbours are PASSABLE: passable
		// tile 4 * cost, breakable 3 * cost + 1. Then the 4 straight neighbours (EAST, NORTH, WEST, SOUTH) that are not
		// impassable: 3 * cost.
		private static void ComputeEdges(int2 position, in CombatGrid.UnsafeLayer<CombatGrid.MovementTile> movement, ref UnsafeList<Edge> edges)
		{
			CombatGrid.MovementTile current = movement[position];
			edges.Clear();
			for (int dy = -1; dy < 2; dy += 2)
			{
				for (int dx = -1; dx < 2; dx += 2)
				{
					if (movement[position + new int2(dx, 0)].type != CombatGrid.MovementTile.Type.PASSABLE
						|| movement[position + new int2(0, dy)].type != CombatGrid.MovementTile.Type.PASSABLE)
					{
						continue;
					}
					int2 diagonal = position + new int2(dx, dy);
					CombatGrid.MovementTile tile = movement[diagonal];
					if (tile.type == CombatGrid.MovementTile.Type.BREAKABLE)
					{
						edges.Add(new Edge(diagonal, Cost(tile, current) * STRAIGHT_LENGTH + 1));
					}
					else if (tile.type == CombatGrid.MovementTile.Type.PASSABLE)
					{
						edges.Add(new Edge(diagonal, Cost(tile, current) * DIAGONAL_LENGTH));
					}
				}
			}
			for (int o = 0; o < 4; o++)
			{
				int2 next = position + Direction(o);
				CombatGrid.MovementTile tile = movement[next];
				if (tile.type != CombatGrid.MovementTile.Type.IMPASSABLE)
				{
					edges.Add(new Edge(next, Cost(tile, current) * STRAIGHT_LENGTH));
				}
			}
		}

		// Entering another tile of the building being broken (same deduplicateId) costs like a passable tile.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int Cost(in CombatGrid.MovementTile tile, in CombatGrid.MovementTile current)
		{
			if (current.deduplicateId.HasValue && tile.deduplicateId.HasValue && tile.deduplicateId.Value == current.deduplicateId.Value)
			{
				return CombatGrid.MovementTile.Passable.weight;
			}
			return tile.weight;
		}
	}
}
