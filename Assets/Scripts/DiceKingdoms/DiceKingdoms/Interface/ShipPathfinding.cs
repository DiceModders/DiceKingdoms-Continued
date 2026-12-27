using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Ship routes (visual only). The original used the A* Pathfinding Project 4.2.15 (AstarPath + Seeker) with the
	// scene's grid graph: 320 x 320 nodes of size 1 centred on (0.5, -3, 0.5), heights from a thick downward cast
	// (diameter 1.5, from 10 above) against the ShipObstacle layer (island meshes, docks, water rocks), every node
	// walkable, 8 neighbours, initial penalty 30000 + 10 x node height in mm (water nodes at -3 cost 0, land is very
	// expensive), Euclidean heuristic; the ship's Seeker added the exact start/end points and a simple smooth
	// (uniform segments of 2, 2 iterations, strength 0.5). This class rebuilds that: the scan runs as a batch of
	// SpherecastCommands, the search as a Burst job. The graph is rescanned when the combat interface is enabled
	// (the original's ScanAsync), i.e. once per combat phase.
	public static class ShipPathfinding
	{
		private const int WIDTH = 320;

		private const int DEPTH = 320;

		private const int NODE_COUNT = WIDTH * DEPTH;

		private const float CENTER_X = 0.5f;

		private const float CENTER_Y = -3f;

		private const float CENTER_Z = 0.5f;

		private const float FROM_HEIGHT = 10f;

		private const float THICK_RAYCAST_RADIUS = 0.75f;

		private const int SHIP_OBSTACLE_LAYER = 21;

		private const uint INITIAL_PENALTY = 30000;

		private const float PENALTY_POSITION_FACTOR = 10f;

		private const float SMOOTH_MAX_SEGMENT_LENGTH = 2f;

		private const int SMOOTH_ITERATIONS = 2;

		private const float SMOOTH_STRENGTH = 0.5f;

		private static NativeArray<uint> penalties;

		private static NativeArray<int> heights;

		private static NativeArray<SpherecastCommand> pendingCommands;

		private static NativeArray<RaycastHit> pendingHits;

		private static JobHandle pendingScan;

		private static bool scanPending;

		private static readonly List<Vector3> scratch = new List<Vector3>(64);

		// World position of node (x, z) at height y (node centres: x - 159, z - 159).
		private static Vector3 NodePosition(int x, int z, float y)
		{
			return new Vector3(CENTER_X - WIDTH * 0.5f + x + 0.5f, y, CENTER_Z - DEPTH * 0.5f + z + 0.5f);
		}

		private static int2 NodeAt(Vector3 position)
		{
			int x = Mathf.FloorToInt(position.x - (CENTER_X - WIDTH * 0.5f));
			int z = Mathf.FloorToInt(position.z - (CENTER_Z - DEPTH * 0.5f));
			return new int2(math.clamp(x, 0, WIDTH - 1), math.clamp(z, 0, DEPTH - 1));
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void RegisterDispose()
		{
			Application.quitting -= Dispose;
			Application.quitting += Dispose;
		}

		private static void Dispose()
		{
			CompleteScan();
			if (penalties.IsCreated)
			{
				penalties.Dispose();
				heights.Dispose();
			}
		}

		// Starts a scan of the current ShipObstacle colliders (the casts run on worker threads).
		public static void Scan()
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Ships.Auto();
#endif
			CompleteScan();
			Physics.SyncTransforms();
			pendingCommands = new NativeArray<SpherecastCommand>(NODE_COUNT, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
			pendingHits = new NativeArray<RaycastHit>(NODE_COUNT, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
			QueryParameters parameters = new QueryParameters(1 << SHIP_OBSTACLE_LAYER, false, QueryTriggerInteraction.Ignore, false);
			for (int z = 0; z < DEPTH; z++)
			{
				for (int x = 0; x < WIDTH; x++)
				{
					Vector3 origin = NodePosition(x, z, CENTER_Y) + Vector3.up * FROM_HEIGHT;
					pendingCommands[z * WIDTH + x] = new SpherecastCommand(origin, THICK_RAYCAST_RADIUS, Vector3.down, parameters, FROM_HEIGHT + 0.005f);
				}
			}
			pendingScan = SpherecastCommand.ScheduleBatch(pendingCommands, pendingHits, 256, 1);
			scanPending = true;
		}

		private static void CompleteScan()
		{
			if (!scanPending)
			{
				return;
			}
			scanPending = false;
			pendingScan.Complete();
			if (!penalties.IsCreated)
			{
				penalties = new NativeArray<uint>(NODE_COUNT, Allocator.Persistent);
				heights = new NativeArray<int>(NODE_COUNT, Allocator.Persistent);
			}
			for (int i = 0; i < NODE_COUNT; i++)
			{
				RaycastHit hit = pendingHits[i];
				// A miss leaves the result zeroed (no normal): the node stays at the graph's base height.
				float y = hit.normal.sqrMagnitude > 0f ? hit.point.y : CENTER_Y;
				int yMm = (int)System.Math.Round(y * 1000.0);
				heights[i] = yMm;
				// The original added the (possibly negative) height term to a uint: a node a hair below the base
				// height wrapped to a huge penalty. Kept as "practically closed".
				long penalty = INITIAL_PENALTY + (long)Mathf.RoundToInt(yMm * PENALTY_POSITION_FACTOR);
				penalties[i] = penalty < 0 ? 1_000_000_000u : (uint)math.min(penalty, 1_000_000_000L);
			}
			pendingCommands.Dispose();
			pendingHits.Dispose();
		}

		// Route from start to end (world), already smoothed, or null when no scan exists (the ship then sails
		// straight, like the original on a path error).
		public static Vector3[] FindPath(Vector3 start, Vector3 end)
		{
#if DEVELOPMENT_BUILD || UNITY_EDITOR
			using Unity.Profiling.ProfilerMarker.AutoScope scope = DiceKingdoms.Meta.SpeedMarkers.Ships.Auto();
#endif
			CompleteScan();
			if (!penalties.IsCreated)
			{
				return null;
			}
			int2 startNode = NodeAt(start);
			int2 endNode = NodeAt(end);
			NativeList<int> nodes = new NativeList<int>(256, Allocator.TempJob);
			SearchJob job = new SearchJob
			{
				penalties = penalties,
				heights = heights,
				start = startNode.y * WIDTH + startNode.x,
				end = endNode.y * WIDTH + endNode.x,
				path = nodes
			};
			job.Run();
			List<Vector3> points = scratch;
			points.Clear();
			if (nodes.Length == 0)
			{
				nodes.Dispose();
				return null;
			}
			// StartEndModifier (exact start/end points added in front of / after the node path).
			points.Add(start);
			for (int i = 0; i < nodes.Length; i++)
			{
				int index = nodes[i];
				points.Add(NodePosition(index % WIDTH, index / WIDTH, heights[index] * 0.001f));
			}
			points.Add(end);
			nodes.Dispose();
			return Smooth(points);
		}

		// SimpleSmoothModifier, Simple mode with uniform segment length.
		private static Vector3[] Smooth(List<Vector3> path)
		{
			if (path.Count < 2)
			{
				return path.ToArray();
			}
			float pathLength = 0f;
			for (int i = 0; i < path.Count - 1; i++)
			{
				pathLength += Vector3.Distance(path[i], path[i + 1]);
			}
			List<Vector3> subdivided = new List<Vector3>(Mathf.FloorToInt(pathLength / SMOOTH_MAX_SEGMENT_LENGTH) + 2);
			float distanceAlong = 0f;
			for (int i = 0; i < path.Count - 1; i++)
			{
				Vector3 a = path[i];
				Vector3 b = path[i + 1];
				float length = Vector3.Distance(a, b);
				while (distanceAlong < length)
				{
					subdivided.Add(Vector3.Lerp(a, b, distanceAlong / length));
					distanceAlong += SMOOTH_MAX_SEGMENT_LENGTH;
				}
				distanceAlong -= length;
			}
			subdivided.Add(path[path.Count - 1]);
			for (int iteration = 0; iteration < SMOOTH_ITERATIONS; iteration++)
			{
				Vector3 previous = subdivided[0];
				for (int i = 1; i < subdivided.Count - 1; i++)
				{
					Vector3 current = subdivided[i];
					subdivided[i] = Vector3.Lerp(current, (previous + subdivided[i + 1]) / 2f, SMOOTH_STRENGTH);
					previous = current;
				}
			}
			return subdivided.ToArray();
		}

		// A* over the 8-connected grid: step 1000 (straight) / 1414 (diagonal) + the entered node's penalty;
		// heuristic = Euclidean distance in mm between node positions (with their heights).
		[BurstCompile]
		private struct SearchJob : IJob
		{
			[ReadOnly]
			public NativeArray<uint> penalties;

			[ReadOnly]
			public NativeArray<int> heights;

			public int start;

			public int end;

			public NativeList<int> path;

			public void Execute()
			{
				NativeArray<ulong> g = new NativeArray<ulong>(NODE_COUNT, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
				NativeArray<int> parent = new NativeArray<int>(NODE_COUNT, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
				NativeArray<byte> state = new NativeArray<byte>(NODE_COUNT, Allocator.Temp, NativeArrayOptions.ClearMemory);
				NativeList<long> heap = new NativeList<long>(1024, Allocator.Temp);
				g[start] = 0;
				parent[start] = -1;
				state[start] = 1;
				Push(ref heap, H(start), start);
				bool found = false;
				while (heap.Length > 0)
				{
					int node = Pop(ref heap);
					if (state[node] == 2)
					{
						continue;
					}
					state[node] = 2;
					if (node == end)
					{
						found = true;
						break;
					}
					int x = node % WIDTH;
					int z = node / WIDTH;
					for (int dz = -1; dz <= 1; dz++)
					{
						for (int dx = -1; dx <= 1; dx++)
						{
							if (dx == 0 && dz == 0)
							{
								continue;
							}
							int nx = x + dx;
							int nz = z + dz;
							if ((uint)nx >= WIDTH || (uint)nz >= DEPTH)
							{
								continue;
							}
							int next = nz * WIDTH + nx;
							if (state[next] == 2)
							{
								continue;
							}
							ulong cost = g[node] + (dx != 0 && dz != 0 ? 1414ul : 1000ul) + penalties[next];
							if (state[next] == 0 || cost < g[next])
							{
								g[next] = cost;
								parent[next] = node;
								state[next] = 1;
								Push(ref heap, cost + H(next), next);
							}
						}
					}
				}
				if (found)
				{
					for (int node = end; node != -1; node = parent[node])
					{
						path.Add(node);
					}
					for (int i = 0, j = path.Length - 1; i < j; i++, j--)
					{
						int swap = path[i];
						path[i] = path[j];
						path[j] = swap;
					}
				}
			}

			private ulong H(int node)
			{
				float dx = (node % WIDTH - end % WIDTH) * 1000f;
				float dz = (node / WIDTH - end / WIDTH) * 1000f;
				float dy = heights[node] - heights[end];
				return (ulong)math.round(math.sqrt(dx * dx + dy * dy + dz * dz));
			}

			// Min-heap of (f << 20 | node) keys (node < 2^17; f capped below 2^43).
			private static void Push(ref NativeList<long> heap, ulong f, int node)
			{
				long key = ((long)math.min(f, (1ul << 43) - 1) << 20) | (uint)node;
				heap.Add(key);
				int i = heap.Length - 1;
				while (i > 0)
				{
					int p = (i - 1) >> 1;
					if (heap[p] <= key)
					{
						break;
					}
					heap[i] = heap[p];
					i = p;
				}
				heap[i] = key;
			}

			private static int Pop(ref NativeList<long> heap)
			{
				long top = heap[0];
				long last = heap[heap.Length - 1];
				heap.RemoveAt(heap.Length - 1);
				int count = heap.Length;
				if (count > 0)
				{
					int i = 0;
					while (true)
					{
						int c = 2 * i + 1;
						if (c >= count)
						{
							break;
						}
						if (c + 1 < count && heap[c + 1] < heap[c])
						{
							c++;
						}
						if (heap[c] >= last)
						{
							break;
						}
						heap[i] = heap[c];
						i = c;
					}
					heap[i] = last;
				}
				return (int)(top & 0xFFFFF);
			}
		}
	}
}
