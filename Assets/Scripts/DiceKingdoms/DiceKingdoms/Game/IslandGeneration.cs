using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DiceKingdoms.Interface;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Utility;
using Utility.Generation;
using Utility.Inspector;

namespace DiceKingdoms.Game
{
	// Island shape generation (GenerateJob, host only) and the island ground mesh + height map (MeshJob, every machine).
	// Both are Burst jobs.
	[StructLayout((LayoutKind)0, Size = 1)]
	public readonly struct IslandGeneration
	{
		private struct ConnectedComponents<T> : IDisposable where T : unmanaged
		{
			public struct Component : IDisposable
			{
				public UnsafeList<int2> positions;

				public Component(Allocator allocator)
				{
					positions = new UnsafeList<int2>(0, allocator);
				}

				public void Add(int2 position)
				{
					positions.Add(position);
				}

				public void Dispose()
				{
					positions.Dispose();
				}
			}

			public NativeList<Component> components;

			public ConnectedComponents(Allocator allocator)
			{
				components = new NativeList<Component>(allocator);
			}

			public void Add(Component component)
			{
				components.Add(component);
			}

			public void Dispose()
			{
				for (int i = 0; i < components.Length; i++)
				{
					components[i].Dispose();
				}
				components.Dispose();
			}
		}

		[Serializable]
		public struct Parameters
		{
			[Serializable]
			public struct HardLimit
			{
				public int radius;

				public int power;

				// |dx|^power + |dy|^power <= radius^power from the grid centre (size / 2), wrapping int powers.
				public bool IsWithin(int2 size, int2 position)
				{
					int dx = position.x - size.x / 2;
					int dy = position.y - size.y / 2;
					dx = dx < 0 ? -dx : dx;
					dy = dy < 0 ? -dy : dy;
					return global::Utility.IntMath.Pow(dx, power) + global::Utility.IntMath.Pow(dy, power) <= global::Utility.IntMath.Pow(radius, power);
				}
			}

			[Serializable]
			public struct Altitude
			{
				public float noiseHorizontalOffsetScale;

				public float noiseHorizontalScale;

				public float distancePower;

				public float noiseVerticalScale;

				public float distanceVerticalScale;

				public float verticalOffset;

				public int islandMinSize;
			}

			[Serializable]
			public struct Moisture
			{
				public float horizontalOffsetScale;

				public float horizontalScale;
			}

			[Serializable]
			public struct Sand
			{
				public float margin;

				public int minSize;
			}

			[Serializable]
			public struct InnerCliffs
			{
				public int2 numberMains;

				public int2 numberExtensions;

				public int minDistance;

				public int minSpacing;
			}

			[Serializable]
			public struct Nature
			{
				[Serializable]
				public struct Blobs
				{
					public float2 moistureRange;

					public float minDistance;

					public Gaussian count;

					public Gaussian size;
				}

				[Serializable]
				public struct Dots
				{
					public float idealMoisture;

					public float maximumMoistureAmplitude;

					public float probabilityAtIdealMoisture;

					public float probabilityAtMaximumMoistureAmplitude;

					public float probabilityPower;

					public float maximumDistance;

					public int validMarginDistance;

					public int maxCount;
				}

				public Blobs trees;

				public Blobs rocks;

				public Dots fish;

				public float flowerProbability;
			}

			[Serializable]
			public struct Gaussian
			{
				public float average;

				public float deviation;
			}

			[Header("Hard Limit")]
			public HardLimit hardLimit;

			[Header("Altitude")]
			public Altitude altitude;

			[Header("Moisture")]
			public Moisture moisture;

			[Header("Sand")]
			public Sand sand;

			[Header("InnerCliffs")]
			public InnerCliffs innerCliffs;

			[Header("Nature")]
			public Nature nature;
		}

		public struct References : IDisposable
		{
			public UnsafeList<InnerCliff.Key> innerCliffKeys;

			public References(IEnumerable<InnerCliff.Key> innerCliffKeys, Allocator allocator)
			{
				this.innerCliffKeys = new UnsafeList<InnerCliff.Key>(0, allocator);
				foreach (InnerCliff.Key key in innerCliffKeys)
				{
					this.innerCliffKeys.Add(key);
				}
			}

			public void Dispose()
			{
				innerCliffKeys.Dispose();
			}
		}

		// Altitude / moisture fields of one generated island (simplex noise with random offsets).
		private readonly struct NoiseLayers
		{
			private readonly Parameters parameters;

			private readonly float2 center;

			private readonly int2 size;

			private readonly float2 altitudeOffset;

			private readonly float2 moistureOffset;

			public NoiseLayers(Parameters parameters, float2 center, int2 size, float2 altitudeOffset, float2 moistureOffset)
			{
				this.parameters = parameters;
				this.center = center;
				this.size = size;
				this.altitudeOffset = altitudeOffset;
				this.moistureOffset = moistureOffset;
			}

			// Distance(p) = (|dx|^p + |dy|^p)^(1/p) from the centre, float math.pow (Burst float pow, as in the original
			// Burst code). Distance(position) and Distance(size) are taken through one float2 pow per step, the way the
			// original evaluates them (vector pow); lanes are independent.
			public float Altitude(float2 position)
			{
				float power = parameters.altitude.distancePower;
				float2 sums = new float2(math.csum(math.pow(math.abs(position - center), power)), math.csum(math.pow(math.abs((float2)size - center), power)));
				float2 distances = math.pow(sums, 1f / power);
				float noise = Unity.Mathematics.noise.snoise(position * parameters.altitude.noiseHorizontalScale + altitudeOffset);
				float value = (noise * parameters.altitude.noiseVerticalScale + parameters.altitude.verticalOffset - distances.x / distances.y * parameters.altitude.distanceVerticalScale) * ALTITUDE_SHARPNESS;
				return math.tanh(value);
			}

			public float Moisture(float2 position)
			{
				return Unity.Mathematics.noise.snoise(position * parameters.moisture.horizontalScale + moistureOffset);
			}

			// Draw order: altitude offset, then moisture offset.
			public static NoiseLayers Generate(in Parameters parameters, float2 center, int2 size, ref Unity.Mathematics.Random random)
			{
				float2 altitude = random.NextFloat2() * parameters.altitude.noiseHorizontalOffsetScale;
				float2 moisture = random.NextFloat2() * parameters.moisture.horizontalOffsetScale;
				return new NoiseLayers(parameters, center, size, altitude, moisture);
			}
		}

		// A scheduled GenerateJob; the job owns all its native containers (Dispose frees them).
		public struct GenerateOutput : IDisposable, IComparable<GenerateOutput>
		{
			public struct ScoreData
			{
				public float buildSpace;

				public float naturalResources;

				public float cliffs;

				public float Total => buildSpace + naturalResources + cliffs;
			}

			private GenerateJob job;

			private JobHandle handle;

			public unsafe InnerCliff[] InnerCliffs
			{
				get
				{
					UnsafeList<InnerCliff>* list = job.innerCliffs;
					InnerCliff[] result = new InnerCliff[list->Length];
					for (int i = 0; i < result.Length; i++)
					{
						result[i] = (*list)[i];
					}
					return result;
				}
			}

			public ScoreData Score => job.score[0];

			public GenerateOutput(GenerateJob job, JobHandle handle)
			{
				this.job = job;
				this.handle = handle;
			}

			public void Complete()
			{
				handle.Complete();
			}

			public void GetGround(IslandGrid.Layer<GroundTile> ground)
			{
				foreach (int2 position in job.ground.Positions())
				{
					ground[position] = job.ground[position];
				}
			}

			public void GetNature(IslandGrid.Layer<NatureTile?> nature)
			{
				foreach (int2 position in job.nature.Positions())
				{
					Opt<NatureTile> tile = job.nature[position];
					nature[position] = tile.hasValue ? tile.value : (NatureTile?)null;
				}
			}

			public void Dispose()
			{
				job.Dispose();
			}

			// By total score (single CompareTo).
			public int CompareTo(GenerateOutput other)
			{
				return job.score[0].Total.CompareTo(other.job.score[0].Total);
			}
		}

		// Island surface heights sampled 'subdivide' times per tile; stored relative to bottomLevel (0 = not covered).
		public struct HeightMap : IDisposable
		{
			private readonly int2 size;

			private readonly int subdivide;

			private readonly float bottomLevel;

			private CombatGrid.UnsafeLayer<float> values;

			public bool IsCreated => values.IsCreated;

			// Bilinear between the four nearest samples (outside samples count as bottomLevel).
			public float this[float2 position]
			{
				get
				{
					float2 index = position * subdivide - 0.5f;
					float2 floor = math.floor(index);
					int2 i = (int2)floor;
					float2 f = index - floor;
					float v00 = values[i];
					float v10 = values[i + new int2(1, 0)];
					float v01 = values[i + new int2(0, 1)];
					float v11 = values[i + new int2(1, 1)];
					float sum = v00 * (1f - f.y) * (1f - f.x) + v10 * (1f - f.y) * f.x + v01 * f.y * (1f - f.x) + v11 * f.y * f.x;
					return sum + bottomLevel;
				}
			}

			public float this[int2 index]
			{
				get
				{
					return values[index] + bottomLevel;
				}
				set
				{
					values[index] = value - bottomLevel;
				}
			}

			public HeightMap(int2 size, int subdivide, float bottomLevel, Allocator allocator)
			{
				this.size = size;
				this.subdivide = subdivide;
				this.bottomLevel = bottomLevel;
				values = new CombatGrid.UnsafeLayer<float>(size * subdivide, allocator);
			}

			public float2 IndexOfPosition(float2 position)
			{
				return position * subdivide - 0.5f;
			}

			public float2 PositionOfIndex(int2 index)
			{
				return ((float2)index + 0.5f) / subdivide;
			}

			// Sample indexes whose centres lie in the bounds (+- EPSILON).
			public CombatGrid.UnsafeLayer<float>.PositionsEnumerable IndexesInBounds(Bounds bounds)
			{
				int2 from = (int2)math.ceil(bounds.min * subdivide - 0.5f - EPSILON);
				int2 to = (int2)math.floor(bounds.max * subdivide - 0.5f + EPSILON) + 1;
				return new CombatGrid.UnsafeLayer<float>.PositionsEnumerable(from, to);
			}

			public CombatGrid.UnsafeLayer<float>.PositionsEnumerable Indexes()
			{
				return new CombatGrid.UnsafeLayer<float>.PositionsEnumerable(int2.zero, size * subdivide);
			}

			public HeightMap Copy(Allocator allocator)
			{
				HeightMap copy = new HeightMap(size, subdivide, bottomLevel, allocator);
				copy.values.Load(values);
				return copy;
			}

			public void Dispose()
			{
				values.Dispose();
			}

			internal int Subdivide => subdivide;

			internal float BottomLevel => bottomLevel;

		}

		public struct Bounds
		{
			public float2 min;

			public float2 max;

			public static readonly Bounds EMPTY = new Bounds(new float2(float.PositiveInfinity), new float2(float.NegativeInfinity));

			public Bounds(float2 min, float2 max)
			{
				this.min = min;
				this.max = max;
			}

			public void Add(float2 point)
			{
				min = math.min(min, point);
				max = math.max(max, point);
			}
		}

		// A scheduled MeshJob; Dispose frees the ground copy, the polygon mesh and the height map.
		public struct MeshOutput : IDisposable
		{
			private MeshJob job;

			private JobHandle handle;

			public bool IsCompleted => handle.IsCompleted;

			public PolygonMesh Mesh => job.mesh;

			public HeightMap HeightMap => job.heightMap;

			public MeshOutput(MeshJob job, JobHandle handle)
			{
				this.job = job;
				this.handle = handle;
			}

			public void Complete()
			{
				handle.Complete();
			}

			public void Dispose()
			{
				job.Dispose();
			}
		}

		// Builds the island ground mesh like the original: bevelled grass/hill tiles with cliff walls,
		// meteorite craters with the lava border mesh, a smoothed sand/seabed height field, pier tile meshes; then the
		// height map from all upward faces.
		[BurstCompile]
		public struct MeshJob : IJob, IDisposable
		{
			private enum CornerKind : byte
			{
				EMPTY = 0,
				STRAIGHT = 1,
				CORNER = 2,
				FULL = 3
			}

			// A tile corner direction: offset from a tile to that corner, and the outward angle (NE = 45 deg).
			// NE (1,1) 2, NW (0,1) 6, SW (0,0) 10, SE (1,0) 14 (16ths of a turn); Next = +90 deg.
			private readonly struct Diagonal
			{
				public static Diagonal NE => new Diagonal(new int2(1, 1), new Angle(2));

				public static Diagonal NW => new Diagonal(new int2(0, 1), new Angle(6));

				public static Diagonal SW => new Diagonal(new int2(0, 0), new Angle(10));

				public static Diagonal SE => new Diagonal(new int2(1, 0), new Angle(14));

				public static Diagonal Value(int index)
				{
					switch (index)
					{
					case 0:
						return NE;
					case 1:
						return NW;
					case 2:
						return SW;
					default:
						return SE;
					}
				}

				private int2 CenterToCornerOffset { get; }

				public Angle Angle { get; }

				private int X => CenterToCornerOffset.x;

				private int Y => CenterToCornerOffset.y;

				public int2 Offset => CenterToCornerOffset;

				public Diagonal Next => new Diagonal(new int2(1 - Y, X), Angle + Angle.PI / 2);

				public Diagonal Previous => new Diagonal(new int2(Y, 1 - X), Angle - Angle.PI / 2);

				public Diagonal Opposite => new Diagonal(1 - CenterToCornerOffset, Angle + Angle.PI);

				private Diagonal(int2 centerToCornerOffset, Angle angle)
				{
					CenterToCornerOffset = centerToCornerOffset;
					Angle = angle;
				}

				public int2 Corner(int2 center)
				{
					return center + CenterToCornerOffset;
				}

				public int2 Center(int2 corner)
				{
					return corner - Opposite.CenterToCornerOffset;
				}
			}

			// Angle in 16ths of a turn (wrapping byte).
			private readonly struct Angle : IEquatable<Angle>
			{
				private readonly byte value;

				public static Angle ZERO => new Angle(0);

				public static Angle PI => new Angle(8);

				public float Sin => math.sin(value * (math.PI / 8f));

				public float Cos => math.sin(((value + 4) & 15) * (math.PI / 8f));

				public Angle(byte value)
				{
					this.value = (byte)(value & 15);
				}

				internal Angle(int value)
				{
					this.value = (byte)(value & 15);
				}

				public static Angle operator +(Angle right)
				{
					return right;
				}

				public static Angle operator -(Angle right)
				{
					return new Angle(-right.value);
				}

				public static Angle operator +(Angle left, Angle right)
				{
					return new Angle(left.value + right.value);
				}

				public static Angle operator -(Angle left, Angle right)
				{
					return new Angle(left.value - right.value);
				}

				public static Angle operator *(int left, Angle right)
				{
					return new Angle(left * right.value);
				}

				// Signed: angles above PI count as negative.
				public static Angle operator /(Angle left, int right)
				{
					int v = left.value <= 8 ? left.value : left.value - 16;
					return new Angle(v / right);
				}

				// a + shortest signed difference * weightB / (weightA + weightB) (truncating like the original).
				public static Angle Lerp(Angle a, Angle b, int weightA = 1, int weightB = 1)
				{
					int difference = ((b.value - a.value + 8) & 15) - 8;
					return new Angle(difference * weightB / (weightA + weightB) + a.value);
				}

				public bool Equals(Angle other)
				{
					return value == other.value;
				}

				public override bool Equals(object obj)
				{
					return obj is Angle other && Equals(other);
				}

				public override int GetHashCode()
				{
					return value;
				}

				public static bool operator ==(Angle left, Angle right)
				{
					return left.value == right.value;
				}

				public static bool operator !=(Angle left, Angle right)
				{
					return left.value != right.value;
				}
			}

			private readonly struct WallVerticalStep
			{
				public float2 Offset { get; }

				public int2 ColorOverride { get; }

				public bool HasColorOverride { get; }

				public WallVerticalStep(float2 offset)
				{
					Offset = offset;
					ColorOverride = default;
					HasColorOverride = false;
				}

				public WallVerticalStep(float2 offset, int2 colorOverride)
				{
					Offset = offset;
					ColorOverride = colorOverride;
					HasColorOverride = true;
				}
			}

			private readonly struct WallHorizontalStep
			{
				public float2 Position { get; }

				public Angle Normal { get; }

				public float HorizontalLengthMultiplier { get; }

				public WallHorizontalStep(float2 position, Angle normal, float horizontalLengthMultiplier)
				{
					Position = position;
					Normal = normal;
					HorizontalLengthMultiplier = horizontalLengthMultiplier;
				}

				// Corner step between two wall directions: bisecting normal, offsets stretched by 1 / cos(half angle).
				public WallHorizontalStep(in float2 position, in Angle previousNormal, in Angle nextNormal)
				{
					Position = position;
					Normal = Angle.Lerp(previousNormal, nextNormal);
					HorizontalLengthMultiplier = 1f / Cos((nextNormal - previousNormal) / 2);
				}

				public float3 WithVerticalOffset(in float2 verticalStep, in float depth)
				{
					float2 p = Position + Forward(Normal) * (verticalStep.x * HorizontalLengthMultiplier);
					return new float3(p.x, -(verticalStep.y + depth), p.y);
				}
			}

			// Per-DrawTiles state.
			private struct TilesContext
			{
				public float depth;

				public float offset;

				public CombatGrid.UnsafeLayer<bool> centers;

				public CombatGrid.UnsafeLayer<CornerKind> corners;

				public bool hasBorderMesh;

				public PolygonMesh borderMesh;

				public NativeArray<WallVerticalStep> wallVerticalSteps;
			}

			private struct WallContext
			{
				public bool hasLast;

				public WallHorizontalStep last;

				public int2 color;

				public bool seenFirst;

				public bool hasFirst;

				public WallHorizontalStep first;
			}

			private const float OUTWARD_SPLIT_SQ = 0.25f;

			private const float INSIDE_DEPTH = 100f;

			private const float WALL_INSIDE_SCALE = 10f;

			private const float SQRT2 = 1.41421354f;

			private const float WATER_DISTANCE_FACTOR = 0.25f * 0.9f;

			private const float SEARCH_LIMIT = 4f;

			private const float ALTITUDE_MIN_THRESHOLD = -2.8f;

			private const float MAX_FILTER_RADIUS = 0.24f;

			private const int SMOOTH_PASSES = 6;

			[ReadOnly]
			private CombatGrid.UnsafeLayer<GroundTile> layer;

			[ReadOnly]
			private Biome biome;

			[ReadOnly]
			private PolygonMesh lavaTileMesh;

			[ReadOnly]
			private PolygonMesh pierTileMesh;

			public PolygonMesh mesh;

			public HeightMap heightMap;

			public MeshJob(IslandGrid.Layer<GroundTile> layer, Biome biome, int heightMapSubdivide, PolygonMesh lavaTileMesh, PolygonMesh pierTileMesh)
			{
				this.layer = CombatGrid.UnsafeLayer<GroundTile>.Copy(layer, Allocator.Persistent);
				this.biome = biome;
				this.lavaTileMesh = lavaTileMesh;
				this.pierTileMesh = pierTileMesh;
				mesh = new PolygonMesh(Allocator.Persistent);
				heightMap = new HeightMap(layer.Size, heightMapSubdivide, -WATER_MAX_DEPTH, Allocator.Persistent);
			}

			public void Execute()
			{
				// Floor colours alternate per tile (checkerboard); cliff walls use the biome's cliff cell.
				int2 colorEven;
				int2 colorOdd;
				int2 cliff = new int2(0, 2);
				switch (biome)
				{
				case Biome.PLAINS:
					colorEven = new int2(1, 1);
					colorOdd = new int2(4, 0);
					break;
				case Biome.DESERT:
					colorEven = new int2(4, 1);
					colorOdd = new int2(4, 2);
					cliff = new int2(0, 3);
					break;
				case Biome.SNOW:
					colorEven = new int2(4, 3);
					colorOdd = new int2(4, 4);
					break;
				case Biome.MEDITERRANEAN:
					colorEven = new int2(5, 3);
					colorOdd = new int2(5, 4);
					break;
				case Biome.JUNGLE:
					colorEven = new int2(6, 3);
					colorOdd = new int2(6, 4);
					break;
				default:
					throw new ArgumentOutOfRangeException("biome");
				}

				// Grass and hills: bevel (0.1 out / 0.3 down), cliff to -1.2, underwater slope 4 out to -3.
				NativeArray<WallVerticalStep> steps = new NativeArray<WallVerticalStep>(6, Allocator.Temp);
				steps[0] = new WallVerticalStep(new float2(0f, 0f));
				steps[1] = new WallVerticalStep(new float2(0.1f, 0.1f));
				steps[2] = new WallVerticalStep(new float2(0.1f, 0.2f));
				steps[3] = new WallVerticalStep(new float2(0f, 0.3f));
				steps[4] = new WallVerticalStep(new float2(0f, 1.2f), cliff);
				steps[5] = new WallVerticalStep(new float2(4f, 3f), cliff);
				FixedList64Bytes<GroundTile> land = default;
				land.Add(GroundTile.GRASS);
				land.Add(GroundTile.INNER_CLIFF);
				DrawTiles(land, 0f, 0.2f, steps, colorEven, colorOdd, false, default);
				steps.Dispose();

				// Meteorite craters: floor at -0.25, rim raised above the ground, lava border mesh in concave corners.
				steps = new NativeArray<WallVerticalStep>(6, Allocator.Temp);
				steps[0] = new WallVerticalStep(new float2(-0.1f, 0f));
				steps[1] = new WallVerticalStep(new float2(0f, -0.1f));
				steps[2] = new WallVerticalStep(new float2(0.1f, -0.1f));
				steps[3] = new WallVerticalStep(new float2(0.1f, 0f));
				steps[4] = new WallVerticalStep(new float2(0.1f, 0.1f));
				steps[5] = new WallVerticalStep(new float2(0.1f, 2.9f));
				FixedList64Bytes<GroundTile> craters = default;
				craters.Add(GroundTile.METEORITE);
				int2 lava = new int2(3, 6);
				DrawTiles(craters, 0.25f, 0.1f, steps, lava, lava, true, lavaTileMesh);
				steps.Dispose();

				// Sand and seabed: altitude at half-tile resolution, 6 box-blur passes, shifted down by 3.
				int2 altitudeSize = layer.Size * 2 + 1;
				CombatGrid.UnsafeLayer<float> altitude = new CombatGrid.UnsafeLayer<float>(altitudeSize, Allocator.Temp);
				CombatGrid.UnsafeLayer<float> previous = new CombatGrid.UnsafeLayer<float>(altitudeSize, Allocator.Temp);
				for (int y = 0; y < altitudeSize.y; y++)
				{
					for (int x = 0; x < altitudeSize.x; x++)
					{
						altitude[new int2(x, y)] = Altitude(new float2(x, y) * 0.5f);
					}
				}
				for (int pass = 0; pass < SMOOTH_PASSES; pass++)
				{
					previous.Load(altitude);
					for (int y = 0; y < altitudeSize.y; y++)
					{
						for (int x = 0; x < altitudeSize.x; x++)
						{
							int2 p = new int2(x, y);
							float sum = previous[p] + previous[p + new int2(1, 0)] + previous[p + new int2(0, 1)] + previous[p + new int2(-1, 0)] + previous[p + new int2(0, -1)];
							altitude[p] = sum / 5f;
						}
					}
				}
				for (int y = 0; y < altitudeSize.y; y++)
				{
					for (int x = 0; x < altitudeSize.x; x++)
					{
						int2 p = new int2(x, y);
						altitude[p] = altitude[p] - WATER_MAX_DEPTH;
					}
				}
				DrawAltitude(new int2(0, 5), 2, altitude, ALTITUDE_MIN_THRESHOLD);
				altitude.Dispose();
				previous.Dispose();

				DrawMesh(GroundTile.PIER, pierTileMesh);
				HeightMapFromMesh(in mesh, ref heightMap);
				float radius = MAX_FILTER_RADIUS;
				MaxFilter(ref heightMap, in radius);
			}

			// Distance from a point to a tile square.
			private static float Distance(in float2 position, in int2 tile)
			{
				float dx = D(position.x, tile.x);
				float dy = D(position.y, tile.y);
				return math.sqrt(dx * dx + dy * dy);
			}

			private static float D(float position1d, int tile1d)
			{
				if (position1d < tile1d)
				{
					return tile1d - position1d;
				}
				if (position1d <= tile1d + 1)
				{
					return 0f;
				}
				return position1d - (tile1d + 1);
			}

			// Rises with the distance to open water and peaks on sand: d_water * 0.225 + 2 exp(-(d_sand / 2)^2).
			private float Altitude(in float2 position)
			{
				float water = SEARCH_LIMIT;
				float sand = SEARCH_LIMIT;
				int px = (int)position.x;
				int py = (int)position.y;
				for (int y = py - 4; y <= py + 4; y++)
				{
					for (int x = px - 4; x <= px + 4; x++)
					{
						int2 tile = new int2(x, y);
						GroundTile ground = layer[tile];
						if ((uint)ground < 2u)
						{
							water = math.min(water, Distance(in position, in tile));
						}
						else if (ground == GroundTile.SAND)
						{
							sand = math.min(sand, Distance(in position, in tile));
						}
					}
				}
				float s = sand * 0.5f;
				float bump = math.exp(-(s * s));
				return water * WATER_DISTANCE_FACTOR + bump + bump;
			}

			private void DrawAltitude(int2 color, int subdivide, CombatGrid.UnsafeLayer<float> altitude, float minThreshold)
			{
				int2 size = altitude.Size;
				for (int y = 0; y < size.y - 1; y++)
				{
					for (int x = 0; x < size.x - 1; x++)
					{
						int2 p = new int2(x, y);
						if (altitude[p] < minThreshold)
						{
							continue;
						}
						mesh.StartPolygon(color);
						mesh.Vertex(AltitudePosition(p, subdivide, altitude));
						mesh.Vertex(AltitudePosition(p + new int2(0, 1), subdivide, altitude));
						mesh.Vertex(AltitudePosition(p + new int2(1, 1), subdivide, altitude));
						mesh.Vertex(AltitudePosition(p + new int2(1, 0), subdivide, altitude));
						float2 c = ((float2)p + 0.5f) / subdivide;
						mesh.EndPolygon(new float3(c.x, -INSIDE_DEPTH, c.y));
					}
				}
			}

			private static float3 AltitudePosition(int2 index, int subdivide, in CombatGrid.UnsafeLayer<float> altitude)
			{
				float2 p = (float2)index / subdivide;
				return new float3(p.x, altitude[index], p.y);
			}

			private void DrawMesh(GroundTile tile, PolygonMesh tileMesh)
			{
				int2 size = layer.Size;
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						if (layer[new int2(x, y)] == tile)
						{
							mesh.Append(tileMesh, float4x4.Translate(new float3(x + 0.5f, 0f, y + 0.5f)));
						}
					}
				}
			}

			// Tiles of the given kinds become bevelled floors with walls following wallVerticalSteps. Corner kinds (on the
			// (size+1)^2 corner grid): 4 filled tiles = FULL, 3 = CORNER (concave, filled with a triangle), 2 side by side =
			// STRAIGHT, anything else = EMPTY (convex, chamfered by 'offset').
			private void DrawTiles(FixedList64Bytes<GroundTile> tiles, float depth, float offset, NativeArray<WallVerticalStep> wallVerticalSteps, int2 colorEven, int2 colorOdd, bool hasTileBorderMesh, PolygonMesh tileBorderMesh)
			{
				int2 size = layer.Size;
				TilesContext context = new TilesContext
				{
					depth = depth,
					offset = offset,
					centers = new CombatGrid.UnsafeLayer<bool>(size, Allocator.Temp),
					corners = new CombatGrid.UnsafeLayer<CornerKind>(size + 1, Allocator.Temp),
					hasBorderMesh = hasTileBorderMesh,
					borderMesh = tileBorderMesh,
					wallVerticalSteps = wallVerticalSteps
				};
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 p = new int2(x, y);
						GroundTile tile = layer[p];
						bool contained = false;
						for (int k = 0; k < tiles.Length; k++)
						{
							contained |= tiles[k] == tile;
						}
						context.centers[p] = contained;
					}
				}
				for (int y = 0; y <= size.y; y++)
				{
					for (int x = 0; x <= size.x; x++)
					{
						int2 corner = new int2(x, y);
						int count = 0;
						bool straight = false;
						for (int i = 0; i < 4; i++)
						{
							Diagonal d = Diagonal.Value(i);
							if (context.centers[d.Center(corner)])
							{
								count++;
								if (!straight && context.centers[d.Next.Center(corner)])
								{
									straight = true;
								}
							}
						}
						CornerKind kind = CornerKind.EMPTY;
						if (count == 2)
						{
							kind = straight ? CornerKind.STRAIGHT : CornerKind.EMPTY;
						}
						else if (count == 3)
						{
							kind = CornerKind.CORNER;
						}
						else if (count == 4)
						{
							kind = CornerKind.FULL;
						}
						context.corners[corner] = kind;
					}
				}
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 center = new int2(x, y);
						int2 color = ((x + y) & 1) != 0 ? colorOdd : colorEven;
						Floor(ref mesh, in center, in color, ref context);
						Wall(ref mesh, in center, color, ref context);
					}
				}
				context.corners.Dispose();
				context.centers.Dispose();
			}

			private static float3 WithDepth(in float2 position, ref TilesContext context)
			{
				return new float3(position.x, -context.depth, position.y);
			}

			private static float2 Lerp(int2 from, int2 to, float t)
			{
				return (float2)from + (float2)(to - from) * t;
			}

			// Point between the edge (d, d.Next) and the opposite edge, (0.5 - offset) from the first.
			private static float2 UIntersect(in int2 center, in Diagonal previousDiagonal, ref TilesContext context)
			{
				float2 a = Lerp(previousDiagonal.Corner(center), previousDiagonal.Next.Corner(center), 0.5f);
				float2 b = Lerp(previousDiagonal.Previous.Previous.Corner(center), previousDiagonal.Previous.Corner(center), 0.5f);
				return a + (0.5f - context.offset) * (b - a);
			}

			private static void Floor(ref PolygonMesh mesh, in int2 center, in int2 color, ref TilesContext context)
			{
				float3 inside = new float3(center.x + 0.5f, -INSIDE_DEPTH, center.y + 0.5f);
				float offset = context.offset;
				if (!context.centers[center])
				{
					// Empty tile: fill concave corners (3 filled neighbours) with a triangle.
					for (int i = 0; i < 4; i++)
					{
						Diagonal d = Diagonal.Value(i);
						int2 corner = d.Corner(center);
						if (context.corners[corner] != CornerKind.CORNER)
						{
							continue;
						}
						mesh.StartPolygon(color);
						mesh.Vertex(WithDepth((float2)corner, ref context));
						mesh.Vertex(WithDepth(Lerp(d.Next.Corner(center), corner, offset), ref context));
						mesh.Vertex(WithDepth(Lerp(d.Previous.Corner(center), corner, offset), ref context));
						mesh.EndPolygon(inside);
						if (context.hasBorderMesh)
						{
							float2 origin = Lerp(d.Next.Offset, d.Offset, offset) - 0.5f;
							float2 normal = Forward(d.Angle + Angle.PI);
							PolygonMesh sliced = context.borderMesh.Slice(new float3(origin.x, 0f, origin.y), new float3(normal.x, 0f, normal.y), Allocator.Temp);
							mesh.Append(sliced, float4x4.Translate(new float3(center.x + 0.5f, 0f, center.y + 0.5f)));
							sliced.Dispose();
						}
						if (context.corners[d.Next.Corner(center)] == CornerKind.CORNER)
						{
							// Two concave corners on one side: also fill the middle.
							float f = offset * SQRT2 * 0.5f;
							float2 u = UIntersect(in center, in d, ref context);
							mesh.StartPolygon(color);
							mesh.Vertex(WithDepth(in u, ref context));
							mesh.Vertex(WithDepth(u + (Lerp(d.Next.Next.Corner(center), d.Next.Corner(center), offset) - u) * f, ref context));
							mesh.Vertex(WithDepth(u + (Lerp(d.Previous.Corner(center), corner, offset) - u) * f, ref context));
							mesh.EndPolygon(inside);
						}
					}
					return;
				}
				// Filled tile: one polygon, chamfered at EMPTY corners.
				mesh.StartPolygon(color);
				for (int i = 0; i < 4; i++)
				{
					Diagonal d = Diagonal.Value(i);
					int2 corner = d.Corner(center);
					if (context.corners[corner] == CornerKind.EMPTY)
					{
						mesh.Vertex(WithDepth(Lerp(corner, d.Previous.Corner(center), offset), ref context));
						mesh.Vertex(WithDepth(Lerp(corner, d.Next.Corner(center), offset), ref context));
					}
					else
					{
						mesh.Vertex(WithDepth((float2)corner, ref context));
					}
				}
				mesh.EndPolygon(inside);
			}

			// Walks the 4 corners of the tile and emits the wall path (horizontal steps) around filled tiles and around the
			// concave fills of empty tiles; a path breaks where the wall continues into a neighbouring tile.
			private static void Wall(ref PolygonMesh mesh, in int2 center, int2 color, ref TilesContext context)
			{
				WallContext wall = new WallContext { color = color };
				float offset = context.offset;
				bool filled = context.centers[center];
				for (int i = 0; i < 4; i++)
				{
					Diagonal d = Diagonal.Value(i);
					Angle a = d.Angle;
					int2 corner = d.Corner(center);
					int2 previousCorner = d.Previous.Corner(center);
					int2 nextCorner = d.Next.Corner(center);
					CornerKind kind = context.corners[corner];
					if (filled)
					{
						if (kind == CornerKind.EMPTY)
						{
							Angle na = context.corners[previousCorner] == CornerKind.CORNER ? a : Angle.Lerp(d.Previous.Angle, a);
							Add(ref mesh, new WallHorizontalStep(Lerp(corner, previousCorner, offset), Angle.Lerp(na, a), 1f / Cos((a - na) / 2)), ref context, ref wall);
							Angle nb = context.corners[nextCorner] == CornerKind.CORNER ? a : Angle.Lerp(a, d.Next.Angle);
							Add(ref mesh, new WallHorizontalStep(Lerp(corner, nextCorner, offset), in a, in nb), ref context, ref wall);
						}
						else if (kind == CornerKind.STRAIGHT)
						{
							if (!context.centers[d.Previous.Center(corner)])
							{
								Angle na = Angle.Lerp(d.Previous.Angle, a);
								if (context.corners[previousCorner] == CornerKind.CORNER)
								{
									Add(ref mesh, new WallHorizontalStep(Lerp(corner, previousCorner, offset), Angle.Lerp(a, na), 1f / Cos((na - a) / 2)), ref context, ref wall);
								}
								Add(ref mesh, new WallHorizontalStep((float2)corner, na, 1f), ref context, ref wall);
								Remove(ref wall);
							}
							else
							{
								Angle na = Angle.Lerp(a, d.Next.Angle);
								Remove(ref wall);
								Add(ref mesh, new WallHorizontalStep((float2)corner, na, 1f), ref context, ref wall);
								if (context.corners[nextCorner] == CornerKind.CORNER)
								{
									Add(ref mesh, new WallHorizontalStep(Lerp(corner, nextCorner, offset), Angle.Lerp(na, a), 1f / Cos((a - na) / 2)), ref context, ref wall);
								}
							}
						}
						else
						{
							Remove(ref wall);
						}
						continue;
					}
					if (kind != CornerKind.CORNER)
					{
						Remove(ref wall);
						continue;
					}
					// Empty tile with a concave fill at this corner: the wall faces into the tile (normal + PI).
					float f = offset * SQRT2 * 0.5f;
					CornerKind previousKind = context.corners[previousCorner];
					if (previousKind == CornerKind.EMPTY)
					{
						Angle n = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(Lerp(previousCorner, corner, offset), n, 1f), ref context, ref wall);
					}
					else if (previousKind == CornerKind.STRAIGHT)
					{
						Angle n1 = Angle.Lerp(d.Previous.Angle, a) + Angle.PI;
						Angle n2 = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(Lerp(previousCorner, corner, offset), Angle.Lerp(n1, n2), 1f / Cos((n2 - n1) / 2)), ref context, ref wall);
					}
					else if (previousKind == CornerKind.CORNER)
					{
						Diagonal previous = d.Previous;
						float2 u = UIntersect(in center, in previous, ref context);
						float2 q = u + (Lerp(nextCorner, corner, offset) - u) * f;
						Angle n1 = Angle.Lerp(d.Previous.Angle, a) + Angle.PI;
						Angle n2 = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(q, Angle.Lerp(n1, n2), 1f / Cos((n2 - n1) / 2)), ref context, ref wall);
					}
					CornerKind nextKind = context.corners[nextCorner];
					if (nextKind == CornerKind.EMPTY)
					{
						Angle n = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(Lerp(nextCorner, corner, offset), in n, in n), ref context, ref wall);
					}
					else if (nextKind == CornerKind.STRAIGHT)
					{
						Angle n1 = Angle.Lerp(d.Next.Angle, a) + Angle.PI;
						Angle n2 = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(Lerp(nextCorner, corner, offset), in n1, in n2), ref context, ref wall);
					}
					else if (nextKind == CornerKind.CORNER)
					{
						float2 u = UIntersect(in center, in d, ref context);
						float2 p = u + (Lerp(previousCorner, corner, offset) - u) * f;
						Angle n1 = Angle.Lerp(d.Next.Angle, a) + Angle.PI;
						Angle n2 = a + Angle.PI;
						Add(ref mesh, new WallHorizontalStep(in p, in n1, in n2), ref context, ref wall);
					}
				}
				if (wall.hasFirst)
				{
					Add(ref mesh, wall.first, ref context, ref wall);
				}
			}

			// Adds one horizontal step; between it and the previous one a quad per vertical step pair is drawn.
			// Segments longer than 0.5 are split at their middle first.
			private static void Add(ref PolygonMesh mesh, WallHorizontalStep horizontalStep, ref TilesContext context, ref WallContext wall)
			{
				if (wall.hasLast)
				{
					WallHorizontalStep last = wall.last;
					if (math.lengthsq(last.Position - horizontalStep.Position) > OUTWARD_SPLIT_SQ)
					{
						WallHorizontalStep middle = new WallHorizontalStep(last.Position + (horizontalStep.Position - last.Position) * 0.5f, Angle.Lerp(horizontalStep.Normal, last.Normal), 1f / Cos((last.Normal - horizontalStep.Normal) / 2));
						Add(ref mesh, middle, ref context, ref wall);
						last = wall.last;
					}
					NativeArray<WallVerticalStep> steps = context.wallVerticalSteps;
					float depth = context.depth;
					for (int k = 1; k < steps.Length; k++)
					{
						WallVerticalStep previous = steps[k - 1];
						WallVerticalStep v = steps[k];
						mesh.StartPolygon(v.HasColorOverride ? v.ColorOverride : wall.color);
						float2 previousOffset = previous.Offset;
						float2 offset = v.Offset;
						mesh.Vertex(last.WithVerticalOffset(in previousOffset, in depth));
						mesh.Vertex(horizontalStep.WithVerticalOffset(in previousOffset, in depth));
						mesh.Vertex(horizontalStep.WithVerticalOffset(in offset, in depth));
						mesh.Vertex(last.WithVerticalOffset(in offset, in depth));
						float2 inside = horizontalStep.Position + Forward(horizontalStep.Normal) * (-offset.y * WALL_INSIDE_SCALE * horizontalStep.HorizontalLengthMultiplier);
						mesh.EndPolygon(new float3(inside.x, -(depth + offset.x * WALL_INSIDE_SCALE), inside.y));
					}
				}
				wall.hasLast = true;
				wall.last = horizontalStep;
				if (!wall.seenFirst)
				{
					wall.hasFirst = true;
					wall.first = horizontalStep;
					wall.seenFirst = true;
				}
			}

			private static void Remove(ref WallContext wall)
			{
				wall.hasLast = false;
				wall.last = default;
				wall.seenFirst = true;
			}

			private static float Sin(Angle angle)
			{
				return angle.Sin;
			}

			private static float Cos(Angle angle)
			{
				return angle.Cos;
			}

			private static float2 Forward(Angle angle)
			{
				return new float2(angle.Cos, angle.Sin);
			}

			public void Dispose()
			{
				layer.Dispose();
				mesh.Dispose();
				heightMap.Dispose();
			}
		}

		private const float EPSILON = 1E-06f;

		private const float WATER_MAX_DEPTH = 3f;

		// Noise altitude is sharpened by tanh(x * 10).
		private const float ALTITUDE_SHARPNESS = 10f;

		public static MeshOutput BuildMesh(IslandGrid.Layer<GroundTile> layer, Biome biome, int heightMapSubdivide, PolygonMesh lavaTileMesh, PolygonMesh pierTileMesh)
		{
			MeshJob job = new MeshJob(layer, biome, heightMapSubdivide, lavaTileMesh, pierTileMesh);
			JobHandle handle = job.Schedule();
			JobHandle.ScheduleBatchedJobs();
			return new MeshOutput(job, handle);
		}

		// Test helper (original: the island's noise altitude as a mesh, 4 samples per tile).
		public static PolygonMesh BuildAltitudeMesh(in Parameters parameters, float2 center, int2 size, ref Unity.Mathematics.Random random)
		{
			PolygonMesh result = new PolygonMesh(Allocator.Temp);
			NoiseLayers noiseLayers = NoiseLayers.Generate(in parameters, center, size, ref random);
			for (int y = 0; y < size.y * 4; y++)
			{
				for (int x = 0; x < size.x * 4; x++)
				{
					result.StartPolygon(new int2(0, 5));
					result.Vertex(AltitudePoint(new int2(x, y), in noiseLayers));
					result.Vertex(AltitudePoint(new int2(x, y + 1), in noiseLayers));
					result.Vertex(AltitudePoint(new int2(x + 1, y + 1), in noiseLayers));
					result.Vertex(AltitudePoint(new int2(x + 1, y), in noiseLayers));
					float2 c = (new float2(x, y) + 0.5f) * 0.25f;
					result.EndPolygon(new float3(c.x, -100f, c.y));
				}
			}
			return result;
		}

		private static float3 AltitudePoint(int2 index, in NoiseLayers noiseLayers)
		{
			float2 p = (float2)index * 0.25f;
			return new float3(p.x, noiseLayers.Altitude(p), p.y);
		}

		// Test helper (original: runs a mesh job synchronously and meshes its height map).
		public static PolygonMesh BuildHeightMapMesh(IslandGrid.Layer<GroundTile> layer, Biome biome, int heightMapSubdivide, PolygonMesh lavaTileMesh, PolygonMesh pierTileMesh)
		{
			MeshJob job = new MeshJob(layer, biome, heightMapSubdivide, lavaTileMesh, pierTileMesh);
			job.Schedule().Complete();
			HeightMap heightMap = job.heightMap;
			PolygonMesh result = new PolygonMesh(Allocator.Temp);
			int2 size = layer.Size * heightMapSubdivide;
			for (int y = 0; y < size.y; y++)
			{
				for (int x = 0; x < size.x; x++)
				{
					result.StartPolygon(new int2(0, 5));
					result.Vertex(HeightPoint(new int2(x, y), in heightMap));
					result.Vertex(HeightPoint(new int2(x, y + 1), in heightMap));
					result.Vertex(HeightPoint(new int2(x + 1, y + 1), in heightMap));
					result.Vertex(HeightPoint(new int2(x + 1, y), in heightMap));
					float2 c = (new float2(x, y) + 0.5f) / heightMapSubdivide;
					result.EndPolygon(new float3(c.x, -100f, c.y));
				}
			}
			job.Dispose();
			return result;
		}

		private static float3 HeightPoint(int2 index, in HeightMap heightMap)
		{
			float2 p = ((float2)index + 0.5f) / heightMap.Subdivide;
			return new float3(p.x, heightMap[p], p.y);
		}

		// For every upward face, every height sample inside it (in xz) takes max(current, plane height there).
		public static void HeightMapFromMesh(in PolygonMesh mesh, ref HeightMap heightMap)
		{
			NativeList<PolygonMesh.Polygon> polygons = mesh.Polygons;
			int subdivide = heightMap.Subdivide;
			for (int p = 0; p < polygons.Length; p++)
			{
				PolygonMesh.Polygon polygon = polygons[p];
				if (polygon.normal.y <= 0f)
				{
					continue;
				}
				int count = polygon.verticesCount;
				Bounds bounds = new Bounds(new float2(float.PositiveInfinity), new float2(float.NegativeInfinity));
				float3 center = float3.zero;
				for (int i = 0; i < count; i++)
				{
					float3 v = polygon[i];
					bounds.Add(v.xz);
					center += v;
				}
				center /= count;
				if (polygon.normal.y < EPSILON)
				{
					continue;
				}
				foreach (int2 index in heightMap.IndexesInBounds(bounds))
				{
					float2 position = ((float2)index + 0.5f) / subdivide;
					bool inside = true;
					for (int i = 0; i < count; i++)
					{
						float3 a = polygon[i];
						float3 b = polygon[(i + 1) % count];
						float2 n = new float2(b.z - a.z, -(b.x - a.x));
						float2 middle = (a.xz + b.xz) * 0.5f - n * EPSILON;
						if (math.dot(position - middle, n) < 0f)
						{
							inside = false;
							break;
						}
					}
					if (!inside)
					{
						continue;
					}
					float3 normal = polygon.normal;
					float height = center.y - (normal.z * (position.y - center.z) + normal.x * (position.x - center.x)) / normal.y;
					heightMap[index] = math.max(heightMap[index], height);
				}
			}
		}

		// Max over the samples in the square [p - radius, p + radius] of a copy (the original's distance test always
		// passes: it measures the sample against itself, so the filter is square, not round).
		public static void MaxFilter(ref HeightMap heightMap, in float radius)
		{
			HeightMap copy = heightMap.Copy(Allocator.Temp);
			int subdivide = heightMap.Subdivide;
			foreach (int2 index in heightMap.Indexes())
			{
				float value = heightMap[index];
				float2 position = ((float2)index + 0.5f) / subdivide;
				foreach (int2 other in heightMap.IndexesInBounds(new Bounds(position - radius, position + radius)))
				{
					value = math.max(value, copy[other]);
				}
				heightMap[index] = value;
			}
			copy.Dispose();
		}

		// Host-side island shape generation (host only).
		// Same rules, RNG draws and float operation order as the original; float math uses the same
		// Unity.Mathematics functions as the original (float pow/log/tanh/sqrt/round).
		// CompileSynchronously: the editor must never run the managed fallback (its float math differs).
		[BurstCompile(CompileSynchronously = true)]
		public struct GenerateJob : IJob, IDisposable
		{
			private readonly struct EqualsGroundPredicate : IPredicate<GroundTile>
			{
				private readonly GroundTile value;

				public EqualsGroundPredicate(GroundTile value)
				{
					this.value = value;
				}

				public bool Invoke(GroundTile value)
				{
					return value == this.value;
				}
			}

			private Parameters parameters;

			private References references;

			private uint seed;

			public CombatGrid.UnsafeLayer<GroundTile> ground;

			public CombatGrid.UnsafeLayer<Opt<NatureTile>> nature;

			[NativeDisableUnsafePtrRestriction]
			public unsafe UnsafeList<InnerCliff>* innerCliffs;

			public UnsafeList<GenerateOutput.ScoreData> score;

			public unsafe GenerateJob(Parameters parameters, uint seed, References references, CombatGrid.UnsafeLayer<GroundTile> ground, CombatGrid.UnsafeLayer<Opt<NatureTile>> nature, UnsafeList<InnerCliff>* innerCliffs, UnsafeList<GenerateOutput.ScoreData> score)
			{
				this.parameters = parameters;
				this.references = references;
				this.seed = seed;
				this.ground = ground;
				this.nature = nature;
				this.innerCliffs = innerCliffs;
				this.score = score;
				// Placeholder until the job writes the real score.
				this.score.Add(new GenerateOutput.ScoreData { buildSpace = float.NaN, naturalResources = float.NaN, cliffs = float.NaN });
			}

			// The shared state of the generation steps.
			private struct Context
			{
				public Unity.Mathematics.Random random;

				public NoiseLayers noiseLayers;

				public int2 noiseOffset;
			}

			private struct AllowStep
			{
				public int2 position;

				public GroundTile tile;
			}

			// Connected components of one ground tile kind (4-neighbour), numbered in scan order (row-major, the order
			// the original discovers them). Component c = positions[starts[c] .. starts[c + 1]); labels hold c + 1.
			private struct Components : IDisposable
			{
				public CombatGrid.UnsafeLayer<int> labels;

				public UnsafeList<int> starts;

				public UnsafeList<int2> positions;

				public UnsafeList<int2> stack;

				public int Count => starts.Length - 1;

				public Components(int2 size)
				{
					labels = new CombatGrid.UnsafeLayer<int>(size, Allocator.Temp);
					starts = new UnsafeList<int>(16, Allocator.Temp);
					positions = new UnsafeList<int2>(size.x * size.y, Allocator.Temp);
					stack = new UnsafeList<int2>(64, Allocator.Temp);
				}

				public void Compute(in CombatGrid.UnsafeLayer<GroundTile> ground, GroundTile tile)
				{
					int2 size = ground.Size;
					for (int y = 0; y < size.y; y++)
					{
						for (int x = 0; x < size.x; x++)
						{
							labels[new int2(x, y)] = 0;
						}
					}
					starts.Clear();
					positions.Clear();
					starts.Add(0);
					for (int y = 0; y < size.y; y++)
					{
						for (int x = 0; x < size.x; x++)
						{
							int2 start = new int2(x, y);
							if (labels[start] != 0 || ground[start] != tile)
							{
								continue;
							}
							int label = starts.Length;
							labels[start] = label;
							stack.Clear();
							stack.Add(start);
							while (stack.Length > 0)
							{
								int2 position = stack[stack.Length - 1];
								stack.RemoveAt(stack.Length - 1);
								positions.Add(position);
								for (int o = 0; o < 4; o++)
								{
									int2 next = position + Direction(o);
									if (ground.IsWithin(next) && labels[next] == 0 && ground[next] == tile)
									{
										labels[next] = label;
										stack.Add(next);
									}
								}
							}
							starts.Add(positions.Length);
						}
					}
				}

				public void Dispose()
				{
					labels.Dispose();
					starts.Dispose();
					positions.Dispose();
					stack.Dispose();
				}
			}

			private const int MAX_INNER_CLIFF_ATTEMPTS = 256;

			private const int MAX_BLOB_START_ATTEMPTS = 4096;

			private const int CONVOLUTION_KERNEL_SIZE = 5;

			public unsafe void Execute()
			{
				int2 size = ground.Size;
				Context context = default;
				context.random = new Unity.Mathematics.Random(seed);
				context.noiseLayers = NoiseLayers.Generate(in parameters, ground.Center, size, ref context.random);

				// Land: noise altitude >= 0 (NaN -> water).
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						ground[position] = Altitude(position, ref context) >= 0f ? GroundTile.GRASS : GroundTile.WATER;
					}
				}

				// Re-centre: integer mean of the land offsets from size / 2 (also shifts the moisture field), then cut
				// with the hard limit.
				int2 half = size / 2;
				int2 sum = int2.zero;
				int count = 0;
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						if (ground[position].IsLand())
						{
							sum += position - half;
							count++;
						}
					}
				}
				context.noiseOffset = sum / count;
				CombatGrid.UnsafeLayer<GroundTile> copy = new CombatGrid.UnsafeLayer<GroundTile>(size, Allocator.Temp);
				copy.Load(ground);
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						ground[position] = parameters.hardLimit.IsWithin(size, position) ? copy[position + context.noiseOffset] : GroundTile.WATER;
					}
				}
				copy.Dispose();

				// Land pieces: small ones sink; big ones get sand in the water inside their convex hull (shrunk by the
				// sand margin). Hull points are tile corners touching the piece.
				Components components = new Components(size);
				components.Compute(in ground, GroundTile.GRASS);
				for (int c = 0; c < components.Count; c++)
				{
					int from = components.starts[c];
					int to = components.starts[c + 1];
					if (to - from < parameters.altitude.islandMinSize)
					{
						for (int i = from; i < to; i++)
						{
							ground[components.positions[i]] = GroundTile.WATER;
						}
						continue;
					}
					int label = c + 1;
					NativeList<float2> points = new NativeList<float2>(Allocator.Temp);
					for (int y = 0; y < size.y; y++)
					{
						for (int x = 0; x < size.x; x++)
						{
							int2 position = new int2(x, y);
							bool touches = false;
							for (int dy = 0; dy <= 1; dy++)
							{
								for (int dx = 0; dx <= 1; dx++)
								{
									int2 tile = position - new int2(dx, dy);
									if (ground[tile] != GroundTile.WATER && components.labels[tile] == label)
									{
										touches = true;
									}
								}
							}
							if (touches)
							{
								points.Add((float2)position);
							}
						}
					}
					if (points.Length >= 3)
					{
						NativeList<float2> hull = ConvexHull.QuickHull(in points, Allocator.Temp);
						float margin = -parameters.sand.margin;
						for (int y = 0; y < size.y; y++)
						{
							for (int x = 0; x < size.x; x++)
							{
								int2 position = new int2(x, y);
								if (ground[position] == GroundTile.WATER && ConvexHull.IsWithin(hull, (float2)position + 0.5f, margin))
								{
									ground[position] = GroundTile.SAND;
								}
							}
						}
						hull.Dispose();
					}
					points.Dispose();
				}

				// Small sand pieces sink.
				components.Compute(in ground, GroundTile.SAND);
				for (int c = 0; c < components.Count; c++)
				{
					int from = components.starts[c];
					int to = components.starts[c + 1];
					if (to - from < parameters.sand.minSize)
					{
						for (int i = from; i < to; i++)
						{
							ground[components.positions[i]] = GroundTile.WATER;
						}
					}
				}
				components.Dispose();

				// Enclosed water: every tile is raised to the lowest level a path from the corner (open sea) reaches it
				// through (minimax fill; the original recursion's unique fixpoint, here with an explicit stack).
				CombatGrid.UnsafeLayer<GroundTile> allowed = new CombatGrid.UnsafeLayer<GroundTile>(size, Allocator.Temp);
				allowed.Fill(GroundTile.GRASS);
				Allow(ref allowed);
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						ground[position] = Max(ground[position], allowed[position]);
					}
				}
				allowed.Dispose();

				InnerCliffs(ref context);

				Blobs(in parameters.nature.trees, NatureTile.TREE, ref context);
				Blobs(in parameters.nature.rocks, NatureTile.ROCK, ref context);
				Dots(in parameters.nature.fish, NatureTile.FISH, ref context);

				// Flowers: a draw for every free grass tile.
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						if (NatureTileExtensions.ValidOn(NatureTile.FLOWER, ground[position]) && !nature[position].hasValue && context.random.NextFloat() < parameters.nature.flowerProbability)
						{
							nature[position] = Tile(NatureTile.FLOWER);
						}
					}
				}

				float buildSpace = BuildSpace();
				float naturalResources = NaturalResources();
				float cliffs = Cliffs();
				score[0] = new GenerateOutput.ScoreData { buildSpace = buildSpace, naturalResources = naturalResources, cliffs = cliffs };
			}

			// Orientation.VALUES order: EAST, NORTH, WEST, SOUTH.
			private static int2 Direction(int orientation)
			{
				switch (orientation & 3)
				{
				case 0:
					return new int2(1, 0);
				case 1:
					return new int2(0, 1);
				case 2:
					return new int2(-1, 0);
				default:
					return new int2(0, -1);
				}
			}

			private static Opt<NatureTile> Tile(NatureTile tile)
			{
				return new Opt<NatureTile> { hasValue = true, value = tile };
			}

			private float Altitude(int2 position, ref Context context)
			{
				return context.noiseLayers.Altitude((float2)(position + context.noiseOffset) + 0.5f);
			}

			private float Moisture(int2 position, ref Context context)
			{
				return context.noiseLayers.Moisture((float2)(position + context.noiseOffset) + 0.5f);
			}

			private static float Sample(Parameters.Gaussian gaussian, ref Context context)
			{
				return context.random.NextFloatNormal() * gaussian.deviation + gaussian.average;
			}

			private static bool InRange(float value, float2 range)
			{
				if (value < range.x)
				{
					return false;
				}
				return value <= range.y;
			}

			private static int TileAltitude(GroundTile tile)
			{
				switch (tile)
				{
				case GroundTile.WATER:
					return -2;
				case GroundTile.SAND:
					return -1;
				case GroundTile.GRASS:
					return 0;
				default:
					throw new ArgumentOutOfRangeException("tile");
				}
			}

			// The higher tile; the left one on a tie.
			private static GroundTile Max(GroundTile left, GroundTile right)
			{
				return TileAltitude(right) <= TileAltitude(left) ? left : right;
			}

			private void Allow(ref CombatGrid.UnsafeLayer<GroundTile> allowed)
			{
				UnsafeList<AllowStep> stack = new UnsafeList<AllowStep>(256, Allocator.Temp);
				stack.Add(new AllowStep { position = int2.zero, tile = GroundTile.WATER });
				while (stack.Length > 0)
				{
					AllowStep step = stack[stack.Length - 1];
					stack.RemoveAt(stack.Length - 1);
					if (!allowed.IsWithin(step.position))
					{
						continue;
					}
					GroundTile tile = Max(ground[step.position], step.tile);
					if (TileAltitude(tile) < TileAltitude(allowed[step.position]))
					{
						allowed[step.position] = tile;
						for (int o = 0; o < 4; o++)
						{
							stack.Add(new AllowStep { position = step.position + Direction(o), tile = tile });
						}
					}
				}
				stack.Dispose();
			}

			// GridTransform.TransformVector (orientation cos/sin, X mirror) without the throwing property getters.
			private static int2 TransformVector(in GridTransform transform, int2 vector)
			{
				int2 direction = Direction((int)transform.orientation.value);
				int cos = direction.x;
				int sin = direction.y;
				int scaleX = transform.mirroring.value == GridTransform.Mirroring.Value.MIRRORED ? -1 : 1;
				return new int2((vector.x * cos - vector.y * sin) * scaleX, vector.x * sin + vector.y * cos);
			}

			// GridTransform.Orientation.FromDelta.
			private static GridTransform.Orientation.Value FromDelta(int2 delta)
			{
				if (delta.x > 0)
				{
					return GridTransform.Orientation.Value.EAST;
				}
				if (delta.y > 0)
				{
					return GridTransform.Orientation.Value.NORTH;
				}
				if (delta.x < 0)
				{
					return GridTransform.Orientation.Value.WEST;
				}
				if (delta.y < 0)
				{
					return GridTransform.Orientation.Value.SOUTH;
				}
				throw new ArgumentOutOfRangeException("delta");
			}

			private static GridTransform MakeTransform(int2 position, GridTransform.Orientation.Value orientation, GridTransform.Mirroring mirroring)
			{
				GridTransform transform = default;
				transform.position = position;
				transform.orientation = new GridTransform.Orientation(orientation);
				transform.mirroring = mirroring;
				return transform;
			}

			// GridTransform.Transform(GridTransform): child placed in the parent's frame.
			private static GridTransform Compose(in GridTransform parent, in GridTransform child)
			{
				GridTransform.Mirroring mirroring = child.mirroring;
				if (parent.mirroring.value == GridTransform.Mirroring.Value.MIRRORED)
				{
					mirroring = mirroring.Opposite;
				}
				return MakeTransform(parent.position + TransformVector(in parent, child.position), FromDelta(TransformVector(in parent, Direction((int)child.orientation.value))), mirroring);
			}

			// InnerCliff.Positions: the box between Transform(0, 0) and Transform(size - 1).
			private static void Box(in InnerCliff innerCliff, out int2 from, out int2 to)
			{
				int2 a = innerCliff.transform.position;
				int2 b = innerCliff.transform.position + TransformVector(in innerCliff.transform, innerCliff.key.size - 1);
				from = math.min(a, b);
				to = math.max(a, b);
			}

			// All tiles grass and no placed piece within minSpacing (anchor to anchor).
			private unsafe bool Free(in InnerCliff innerCliff, int minSpacing)
			{
				Box(in innerCliff, out int2 from, out int2 to);
				for (int y = from.y; y <= to.y; y++)
				{
					for (int x = from.x; x <= to.x; x++)
					{
						if (ground[new int2(x, y)] != GroundTile.GRASS)
						{
							return false;
						}
					}
				}
				int spacingSq = IntMath.Sq(minSpacing);
				UnsafeList<InnerCliff>* placed = innerCliffs;
				for (int i = 0; i < placed->Length; i++)
				{
					if (IntMath.LengthSq(innerCliff.transform.position - (*placed)[i].transform.position) <= spacingSq)
					{
						return false;
					}
				}
				return true;
			}

			private unsafe void Add(in InnerCliff innerCliff)
			{
				Box(in innerCliff, out int2 from, out int2 to);
				for (int y = from.y; y <= to.y; y++)
				{
					for (int x = from.x; x <= to.x; x++)
					{
						ground[new int2(x, y)] = GroundTile.INNER_CLIFF;
					}
				}
				innerCliffs->Add(innerCliff);
			}

			// Hills: up to numberMains main pieces (256 key draws in total), each at a random spot away from the centre
			// and from other pieces, with up to numberExtensions extension pieces around its border (256 draws each).
			// Extensions go in before their main.
			private void InnerCliffs(ref Context context)
			{
				Parameters.InnerCliffs settings = parameters.innerCliffs;
				UnsafeList<InnerCliff.Key> keys = references.innerCliffKeys;
				int2 size = ground.Size;
				float2 center = ground.Center;
				int numberMains = context.random.NextInt(settings.numberMains.x, settings.numberMains.y + 1);
				int mains = 0;
				for (int attempt = 0; attempt < MAX_INNER_CLIFF_ATTEMPTS; attempt++)
				{
					InnerCliff.Key key = context.random.NextSample(keys);
					if (key.kind != InnerCliff.Kind.MAIN)
					{
						continue;
					}
					int2 position = context.random.NextInt2(size);
					if (math.lengthsq((float)settings.minDistance) > math.lengthsq(center - (float2)position))
					{
						continue;
					}
					GridTransform.Orientation.Value orientation = (GridTransform.Orientation.Value)context.random.NextInt(4);
					InnerCliff main = new InnerCliff { key = key, transform = MakeTransform(position, orientation, default) };
					if (!Free(in main, settings.minSpacing))
					{
						continue;
					}
					int numberExtensions = context.random.NextInt(settings.numberExtensions.x, settings.numberExtensions.y + 1);
					int extensions = 0;
					for (int extensionAttempt = 0; extensionAttempt < MAX_INNER_CLIFF_ATTEMPTS; extensionAttempt++)
					{
						InnerCliff.Key extensionKey = context.random.NextSample(keys);
						if (extensionKey.kind != InnerCliff.Kind.EXTENSION)
						{
							continue;
						}
						// Free slots along each side; a perimeter walk from (0, 0) going EAST, NORTH, WEST, SOUTH.
						int2 free = math.max(main.key.size + 1 - extensionKey.size, int2.zero);
						int perimeter = (free.x + free.y) * 2;
						if (perimeter <= 0)
						{
							continue;
						}
						int step = context.random.NextInt(perimeter);
						int2 corner = int2.zero;
						int side = 0;
						while (true)
						{
							int2 direction = Direction(side);
							int length = direction.x != 0 ? free.x : free.y;
							int sideLength = direction.x != 0 ? main.key.size.x : main.key.size.y;
							if (step < length)
							{
								break;
							}
							corner += direction * (sideLength - 1);
							side = (side + 1) & 3;
							step -= length;
						}
						int outward = (side + 3) & 3;
						int2 local = corner + Direction(side) * step + Direction(outward);
						GridTransform localTransform = MakeTransform(local, (GridTransform.Orientation.Value)outward, default);
						InnerCliff extension = new InnerCliff { key = extensionKey, transform = Compose(in main.transform, in localTransform) };
						if (Free(in extension, 0))
						{
							Add(in extension);
							extensions++;
							if (extensions >= numberExtensions)
							{
								break;
							}
						}
					}
					Add(in main);
					mains++;
					if (mains >= numberMains)
					{
						break;
					}
				}
			}

			// Grass, no nature, at least minDistance from the grid centre, moisture in range.
			private bool Valid(int2 position, float minDistance, float2 moistureRange, ref Context context)
			{
				if (ground[position] != GroundTile.GRASS || nature[position].hasValue)
				{
					return false;
				}
				if (!(FloatMath.Sq(minDistance) <= math.lengthsq(ground.Center - (float2)position)))
				{
					return false;
				}
				return InRange(Moisture(position, ref context), moistureRange);
			}

			// One cluster: a valid start in at most 4095 checked draws (the 4096th draw gives up), then a random-order
			// flood. Quirk kept: a neighbour is queued unless the tile just taken (not the neighbour) is still queued.
			private int Blob(int maxSize, float minDistance, float2 moistureRange, NatureTile tile, ref Context context)
			{
				int2 size = ground.Size;
				int2 start;
				int attempts = 0;
				while (true)
				{
					start = context.random.NextInt2(size);
					attempts++;
					if (attempts >= MAX_BLOB_START_ATTEMPTS)
					{
						return 0;
					}
					if (Valid(start, minDistance, moistureRange, ref context))
					{
						break;
					}
				}
				UnsafeList<int2> open = new UnsafeList<int2>(64, Allocator.Temp);
				open.Add(start);
				int count = 0;
				while (open.Length > 0 && count++ < maxSize)
				{
					int index = context.random.NextBool() ? context.random.NextInt(open.Length) : 0;
					int2 position = open[index];
					open.RemoveAt(index);
					nature[position] = Tile(tile);
					for (int o = 0; o < 4; o++)
					{
						int2 next = position + Direction(o);
						if (!Valid(next, minDistance, moistureRange, ref context))
						{
							continue;
						}
						bool queued = false;
						for (int i = 0; i < open.Length; i++)
						{
							if (open[i].x == position.x && open[i].y == position.y)
							{
								queued = true;
								break;
							}
						}
						if (!queued)
						{
							open.Add(next);
						}
					}
				}
				open.Dispose();
				return count;
			}

			private void Blobs(in Parameters.Nature.Blobs blobs, NatureTile tile, ref Context context)
			{
				int count = (int)math.round(Sample(blobs.count, ref context));
				for (int i = 0; i < count; i++)
				{
					int size = (int)math.round(Sample(blobs.size, ref context));
					Blob(size, blobs.minDistance, blobs.moistureRange, tile, ref context);
				}
			}

			// Single tiles (fish): rows from y = 0; the tile and every tile within validMarginDistance must suit the
			// nature, within maximumDistance of the grid centre, moisture near the ideal, then a draw; stops at maxCount.
			private void Dots(in Parameters.Nature.Dots dots, NatureTile tile, ref Context context)
			{
				int2 size = ground.Size;
				float2 center = ground.Center;
				int margin = dots.validMarginDistance;
				int marginSq = IntMath.Sq(margin);
				int count = 0;
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						if (nature[position].hasValue)
						{
							continue;
						}
						// The original walks SpiralGrid(position, 2 * margin + 1) = this square; the test is all-or-nothing.
						bool valid = true;
						for (int dy = -margin; dy <= margin && valid; dy++)
						{
							for (int dx = -margin; dx <= margin; dx++)
							{
								if (IntMath.LengthSq(new int2(dx, dy)) > marginSq)
								{
									continue;
								}
								if (!NatureTileExtensions.ValidOn(tile, ground[position + new int2(dx, dy)]))
								{
									valid = false;
									break;
								}
							}
						}
						if (!valid)
						{
							continue;
						}
						if (math.lengthsq(center - (float2)position) > FloatMath.Sq(dots.maximumDistance))
						{
							continue;
						}
						float amplitude = math.abs(Moisture(position, ref context) - dots.idealMoisture);
						if (amplitude >= dots.maximumMoistureAmplitude)
						{
							continue;
						}
						float factor = math.pow(1f - amplitude / dots.maximumMoistureAmplitude, dots.probabilityPower);
						float probability = (dots.probabilityAtIdealMoisture - dots.probabilityAtMaximumMoistureAmplitude) * factor + dots.probabilityAtMaximumMoistureAmplitude;
						if (context.random.NextFloat() < probability)
						{
							nature[position] = Tile(tile);
							count++;
							if (count >= dots.maxCount)
							{
								return;
							}
						}
					}
				}
			}

			// Free building room: 5x5 windows (box filter, x then y, valid part only) with no blocking tile; flowers do
			// not block, other nature counts 0.1, anything but grass counts 1.
			private float BuildSpace()
			{
				int2 size = ground.Size;
				CombatGrid.UnsafeLayer<float> values = new CombatGrid.UnsafeLayer<float>(size, Allocator.Temp);
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						float value = 1f;
						if (ground[position] == GroundTile.GRASS)
						{
							Opt<NatureTile> tile = nature[position];
							value = tile.hasValue && tile.value != NatureTile.FLOWER ? 0.1f : 0f;
						}
						values[position] = value;
					}
				}
				// AxisConvolution with the all-ones kernel: sums in kernel order (k = 0..4) per cell, as the original.
				int2 sizeX = new int2(size.x - (CONVOLUTION_KERNEL_SIZE - 1), size.y);
				CombatGrid.UnsafeLayer<float> convolvedX = new CombatGrid.UnsafeLayer<float>(sizeX, Allocator.Temp);
				for (int y = 0; y < sizeX.y; y++)
				{
					for (int x = 0; x < sizeX.x; x++)
					{
						int2 position = new int2(x, y);
						float value = convolvedX[position];
						for (int k = 0; k < CONVOLUTION_KERNEL_SIZE; k++)
						{
							value = values[position + new int2(k, 0)] + value;
						}
						convolvedX[position] = value;
					}
				}
				int2 sizeY = new int2(sizeX.x, sizeX.y - (CONVOLUTION_KERNEL_SIZE - 1));
				CombatGrid.UnsafeLayer<float> convolved = new CombatGrid.UnsafeLayer<float>(sizeY, Allocator.Temp);
				for (int y = 0; y < sizeY.y; y++)
				{
					for (int x = 0; x < sizeY.x; x++)
					{
						int2 position = new int2(x, y);
						float value = convolved[position];
						for (int k = 0; k < CONVOLUTION_KERNEL_SIZE; k++)
						{
							value = convolvedX[position + new int2(0, k)] + value;
						}
						convolved[position] = value;
					}
				}
				float sum = 0f;
				for (int y = 0; y < sizeY.y; y++)
				{
					for (int x = 0; x < sizeY.x; x++)
					{
						sum += math.max(0f, math.min(1f, 1f - convolved[new int2(x, y)]));
					}
				}
				float result = math.log(sum * 8f / (sizeY.x * sizeY.y) + 1f) * 10f;
				convolved.Dispose();
				convolvedX.Dispose();
				values.Dispose();
				return result;
			}

			private float NaturalResources()
			{
				int2 size = nature.Size;
				int trees = 0;
				int rocks = 0;
				int fish = 0;
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						Opt<NatureTile> tile = nature[new int2(x, y)];
						if (!tile.hasValue)
						{
							continue;
						}
						switch (tile.value)
						{
						case NatureTile.TREE:
							trees++;
							break;
						case NatureTile.ROCK:
							rocks++;
							break;
						case NatureTile.FISH:
							fish++;
							break;
						}
					}
				}
				float treeScore = math.log(trees / 20f + 1f);
				float rockScore = math.log(rocks / 20f + 1f);
				float fishScore = math.log(fish / 10f + 0.2f);
				return math.log(treeScore * 2f + rockScore * 3f + fishScore * 3f);
			}

			// Coast length: grass tiles with a water neighbour (outside the grid counts as water).
			private float Cliffs()
			{
				int2 size = ground.Size;
				int count = 0;
				for (int y = 0; y < size.y; y++)
				{
					for (int x = 0; x < size.x; x++)
					{
						int2 position = new int2(x, y);
						if (ground[position] != GroundTile.GRASS)
						{
							continue;
						}
						for (int o = 0; o < 4; o++)
						{
							if (ground[position + Direction(o)] == GroundTile.WATER)
							{
								count++;
								break;
							}
						}
					}
				}
				return math.log((float)(count * 2) / math.max(size.x, size.y)) * 0.5f;
			}

			public unsafe void Dispose()
			{
				references.Dispose();
				ground.Dispose();
				nature.Dispose();
				if (innerCliffs != null)
				{
					UnsafeList<InnerCliff>.Destroy(innerCliffs);
					innerCliffs = null;
				}
				score.Dispose();
			}
		}

		// Schedules one island generation: parameters copied by value, Persistent containers owned
		// by the returned output (Complete, then GetGround / GetNature / InnerCliffs, then Dispose).
		public static unsafe GenerateOutput Generate(in Parameters parameters, in IEnumerable<InnerCliff.Key> innerCliffKeys, in int2 size, in uint seed)
		{
			References references = new References(innerCliffKeys, Allocator.Persistent);
			CombatGrid.UnsafeLayer<GroundTile> ground = new CombatGrid.UnsafeLayer<GroundTile>(size, Allocator.Persistent);
			CombatGrid.UnsafeLayer<Opt<NatureTile>> nature = new CombatGrid.UnsafeLayer<Opt<NatureTile>>(size, Allocator.Persistent);
			UnsafeList<InnerCliff>* innerCliffs = UnsafeList<InnerCliff>.Create(0, Allocator.Persistent);
			UnsafeList<GenerateOutput.ScoreData> score = new UnsafeList<GenerateOutput.ScoreData>(1, Allocator.Persistent);
			GenerateJob job = new GenerateJob(parameters, seed, references, ground, nature, innerCliffs, score);
			JobHandle handle = job.Schedule();
			JobHandle.ScheduleBatchedJobs();
			return new GenerateOutput(job, handle);
		}
	}
}
