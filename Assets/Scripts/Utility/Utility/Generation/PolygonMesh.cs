using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Utility.Generation
{
	// Flat-shaded convex polygons, each with one 8x8 palette cell. Vertices of one polygon are contiguous.
	public struct PolygonMesh : IDisposable
	{
		public struct Polygon
		{
			private unsafe readonly UnsafeList<float3>* vertices;

			private readonly int verticesOffset;

			public int verticesCount;

			public float3 normal;

			public readonly int2 paletteColor;

			public unsafe float3 this[int key]
			{
				get
				{
					return (*vertices)[verticesOffset + key];
				}
				set
				{
					(*vertices)[verticesOffset + key] = value;
				}
			}

			internal int VerticesOffset => verticesOffset;

			public float3 Center
			{
				get
				{
					float3 sum = float3.zero;
					for (int i = 0; i < verticesCount; i++)
					{
						sum += this[i];
					}
					return sum / verticesCount;
				}
			}

			// Sorts the vertices as a fan around vertex 0 so the face points away from 'value', then averages the
			// unit corner normals into the polygon normal.
			public float3 Inside
			{
				set
				{
					float3 towardsInside = Center - value;
					int count = verticesCount;
					for (int n = count - 2; n > 0; n--)
					{
						for (int i = 0; i < n; i++)
						{
							if (!Sorted(in this, towardsInside, i + 1, i + 2))
							{
								float3 a = this[i + 2];
								this[i + 2] = this[i + 1];
								this[i + 1] = a;
							}
						}
					}
					float3 sum = float3.zero;
					for (int i = 0; i < count; i++)
					{
						float3 v = this[i];
						float3 next = this[(i + 1) % count] - v;
						float3 previous = this[(i - 1 + count) % count] - v;
						float3 c = math.cross(next, previous);
						sum += c * (1f / math.sqrt(math.dot(c, c)));
					}
					normal = sum * (1f / math.sqrt(math.dot(sum, sum)));
				}
			}

			public unsafe Polygon(UnsafeList<float3>* vertices, int verticesOffset, int verticesCount, int2 paletteColor)
			{
				this.vertices = vertices;
				this.verticesOffset = verticesOffset;
				this.verticesCount = verticesCount;
				normal = default;
				this.paletteColor = paletteColor;
			}

			private static bool Sorted(in Polygon polygon, float3 towardsInside, int lhs, int rhs)
			{
				float3 origin = polygon[0];
				return math.dot(math.cross(polygon[lhs] - origin, polygon[rhs] - origin), towardsInside) >= 0f;
			}
		}

		// Duplicate vertices closer than 1e-4 are merged when a polygon ends.
		private const float MERGE_DISTANCE_SQ = 1e-8f;

		// Faces imported from meshes are oriented away from a point this far behind their normal.
		private const float INSIDE_DISTANCE = 100f;

		private const float PALETTE_SIZE = 8f;

		private NativeList<float3> vertices;

		private NativeList<Polygon> polygons;

		public readonly NativeList<Polygon> Polygons => polygons;

		public bool IsCreated => vertices.IsCreated;

		public PolygonMesh(Allocator allocator)
		{
			vertices = new NativeList<float3>(allocator);
			polygons = new NativeList<Polygon>(allocator);
		}

		public unsafe void StartPolygon(int2 paletteColor)
		{
			polygons.Add(new Polygon(vertices.GetUnsafeList(), vertices.Length, 0, paletteColor));
		}

		public void Vertex(float3 vertex)
		{
			vertices.Add(vertex);
			polygons.ElementAt(polygons.Length - 1).verticesCount++;
		}

		public void EndPolygon(float3 inside)
		{
			ref Polygon polygon = ref polygons.ElementAt(polygons.Length - 1);
			for (int i = 0; i < polygon.verticesCount; i++)
			{
				for (int j = polygon.verticesCount - 1; j > i; j--)
				{
					if (math.lengthsq(polygon[j] - polygon[i]) < MERGE_DISTANCE_SQ)
					{
						vertices.RemoveAtSwapBack(vertices.Length - polygon.verticesCount + j);
						polygon.verticesCount--;
					}
				}
			}
			if (polygon.verticesCount < 3)
			{
				vertices.Length -= polygon.verticesCount;
				polygons.RemoveAt(polygons.Length - 1);
			}
			else
			{
				polygon.Inside = inside;
			}
		}

		public void Dispose()
		{
			if (vertices.IsCreated)
			{
				vertices.Dispose();
			}
			if (polygons.IsCreated)
			{
				polygons.Dispose();
			}
		}

		// Polygon fans as triangles; normal = polygon normal, uv = centre of the polygon's palette cell. 32-bit indices.
		// Written straight into the mesh's vertex/index buffers by a Burst job (no managed arrays, no GC).
		public Mesh ToMesh()
		{
			int vertexCount = vertices.Length;
			int indexCount = 0;
			for (int i = 0; i < polygons.Length; i++)
			{
				indexCount += (polygons[i].verticesCount - 2) * 3;
			}
			Mesh.MeshDataArray dataArray = Mesh.AllocateWritableMeshData(1);
			Mesh.MeshData data = dataArray[0];
			NativeArray<VertexAttributeDescriptor> layout = new NativeArray<VertexAttributeDescriptor>(3, Allocator.Temp);
			layout[0] = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3);
			layout[1] = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3);
			layout[2] = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2);
			data.SetVertexBufferParams(vertexCount, layout);
			layout.Dispose();
			data.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
			NativeArray<float3> boundsOut = new NativeArray<float3>(2, Allocator.TempJob);
			new FillJob
			{
				vertices = vertices.AsArray(),
				polygons = polygons.AsArray(),
				outVertices = data.GetVertexData<MeshVertex>(),
				outIndices = data.GetIndexData<uint>(),
				bounds = boundsOut
			}.Run();
			Bounds bounds = vertexCount > 0 ? new Bounds((boundsOut[0] + boundsOut[1]) * 0.5f, boundsOut[1] - boundsOut[0]) : default;
			boundsOut.Dispose();
			data.subMeshCount = 1;
			data.SetSubMesh(0, new SubMeshDescriptor(0, indexCount) { bounds = bounds, vertexCount = vertexCount }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
			Mesh mesh = new Mesh { name = "Polygon Mesh" };
			Mesh.ApplyAndDisposeWritableMeshData(dataArray, mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
			mesh.bounds = bounds;
			return mesh;
		}

		private struct MeshVertex
		{
			public float3 position;

			public float3 normal;

			public float2 uv;
		}

		[BurstCompile]
		private struct FillJob : IJob
		{
			[ReadOnly]
			public NativeArray<float3> vertices;

			[ReadOnly]
			public NativeArray<Polygon> polygons;

			[WriteOnly]
			public NativeArray<MeshVertex> outVertices;

			// MeshData vertex and index views share one safety handle; they never overlap.
			[WriteOnly]
			[NativeDisableContainerSafetyRestriction]
			public NativeArray<uint> outIndices;

			public NativeArray<float3> bounds;

			public void Execute()
			{
				float3 min = new float3(float.PositiveInfinity);
				float3 max = new float3(float.NegativeInfinity);
				int index = 0;
				for (int p = 0; p < polygons.Length; p++)
				{
					Polygon polygon = polygons[p];
					uint first = (uint)polygon.VerticesOffset;
					for (int k = 0; k < polygon.verticesCount - 2; k++)
					{
						outIndices[index++] = first;
						outIndices[index++] = first + 1 + (uint)k;
						outIndices[index++] = first + 2 + (uint)k;
					}
					float2 uv = ((float2)polygon.paletteColor + 0.5f) * (1f / PALETTE_SIZE);
					for (int k = 0; k < polygon.verticesCount; k++)
					{
						int v = polygon.VerticesOffset + k;
						float3 position = vertices[v];
						min = math.min(min, position);
						max = math.max(max, position);
						outVertices[v] = new MeshVertex { position = position, normal = polygon.normal, uv = uv };
					}
				}
				bounds[0] = min;
				bounds[1] = max;
			}
		}

		// One polygon per triangle: palette cell from the first corner's uv, oriented away from a point behind the
		// first corner's normal.
		public static PolygonMesh FromMesh(Mesh mesh, Allocator allocator)
		{
			if (mesh == null)
			{
				throw new NullReferenceException();
			}
			PolygonMesh result = new PolygonMesh(allocator);
			int[] triangles = mesh.triangles;
			Vector2[] uv = mesh.uv;
			Vector3[] meshVertices = mesh.vertices;
			Vector3[] normals = mesh.normals;
			for (int t = 0; t + 2 < triangles.Length; t += 3)
			{
				Vector2 cell = uv[triangles[t]] * PALETTE_SIZE;
				result.StartPolygon(new int2((int)cell.x, (int)cell.y));
				float3 sum = float3.zero;
				for (int k = 0; k < 3; k++)
				{
					float3 v = meshVertices[triangles[t + k]];
					sum += v;
					result.Vertex(v);
				}
				float3 normal = normals[triangles[t]];
				result.EndPolygon(sum / 3f - normal * INSIDE_DISTANCE);
			}
			return result;
		}

		// Keeps the part of every polygon on the negative side of the plane (dot(normal, p - origin) <= 0).
		public readonly PolygonMesh Slice(in float3 planeOrigin, in float3 planeNormal, in Allocator allocator)
		{
			PolygonMesh result = new PolygonMesh(allocator);
			for (int p = 0; p < polygons.Length; p++)
			{
				Polygon polygon = polygons[p];
				int count = polygon.verticesCount;
				bool anyIn = false;
				for (int i = 0; i < count; i++)
				{
					if (IsIn(in planeOrigin, in planeNormal, polygon[i]))
					{
						anyIn = true;
						break;
					}
				}
				if (!anyIn)
				{
					continue;
				}
				result.StartPolygon(polygon.paletteColor);
				for (int i = 0; i < count; i++)
				{
					float3 start = polygon[i];
					float3 end = polygon[(i + 1) % count];
					bool startIn = IsIn(in planeOrigin, in planeNormal, start);
					if (startIn)
					{
						result.Vertex(start);
					}
					if (startIn != IsIn(in planeOrigin, in planeNormal, end))
					{
						result.Vertex(Intersect(in planeOrigin, in planeNormal, in start, in end));
					}
				}
				result.EndPolygon(polygon.Center - polygon.normal * INSIDE_DISTANCE);
			}
			return result;
		}

		// Appends every polygon transformed; the orientation point uses the untransformed normal (as the original).
		public void Append(PolygonMesh mesh, float4x4 transform)
		{
			NativeList<Polygon> source = mesh.polygons;
			for (int p = 0; p < source.Length; p++)
			{
				Polygon polygon = source[p];
				StartPolygon(polygon.paletteColor);
				for (int i = 0; i < polygon.verticesCount; i++)
				{
					Vertex(math.transform(transform, polygon[i]));
				}
				EndPolygon(math.transform(transform, polygon.Center) - polygon.normal * INSIDE_DISTANCE);
			}
		}

		private static bool IsIn(in float3 planeOrigin, in float3 planeNormal, in float3 position)
		{
			return math.dot(planeNormal, position - planeOrigin) <= 0f;
		}

		private static float3 Intersect(in float3 planeOrigin, in float3 planeNormal, in float3 start, in float3 end)
		{
			float t = math.dot(planeNormal, planeOrigin - start) / math.dot(planeNormal, end - start);
			return start + (end - start) * t;
		}
	}
}
