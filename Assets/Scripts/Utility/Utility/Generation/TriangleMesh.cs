using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Rendering;

namespace Utility.Generation
{
	// Indexed triangles with one palette cell each; ToMesh splits them into flat-shaded vertices.
	public readonly struct TriangleMesh
	{
		public struct Triangle
		{
			public int vA;

			public int vB;

			public int vC;

			public float3 normal;

			public int2 paletteColor;

			internal TriangleMesh mesh;

			public int this[int key]
			{
				get
				{
					switch ((key % 3 + 3) % 3)
					{
					case 0:
						return vA;
					case 1:
						return vB;
					case 2:
						return vC;
					default:
						throw new System.IndexOutOfRangeException();
					}
				}
				set
				{
					switch ((key % 3 + 3) % 3)
					{
					case 0:
						vA = value;
						break;
					case 1:
						vB = value;
						break;
					case 2:
						vC = value;
						break;
					default:
						throw new System.IndexOutOfRangeException();
					}
				}
			}

			public Vertex VertexA => mesh.vertices[vA];

			public Vertex VertexB => mesh.vertices[vB];

			public Vertex VertexC => mesh.vertices[vC];

			public float3 Center => (mesh.vertices[vA].pos + mesh.vertices[vB].pos + mesh.vertices[vC].pos) / 3f;

			public Vertex V(int index)
			{
				return mesh.vertices[this[index]];
			}

			// Normal = normalized cross(B - A, C - A); flipped (and winding reversed) when it points towards origin.
			public void SetNormalAwayFrom(float3 origin)
			{
				float3 a = mesh.vertices[vA].pos;
				normal = math.normalize(math.cross(mesh.vertices[vB].pos - a, mesh.vertices[vC].pos - a));
				if (math.dot(Center - origin, normal) < 0f)
				{
					Reverse();
				}
			}

			public void Reverse()
			{
				normal = -normal;
				int b = vB;
				vB = vC;
				vC = b;
			}
		}

		public struct Vertex
		{
			public float3 pos;

			public void ProjectOnUnitSphere()
			{
				pos = math.normalize(pos);
			}
		}

		public readonly Vertex[] vertices;

		public readonly Triangle[] triangles;

		public TriangleMesh(Vertex[] vertices, Triangle[] triangles)
		{
			this.vertices = vertices;
			this.triangles = triangles;
			for (int i = 0; i < triangles.Length; i++)
			{
				triangles[i].mesh = this;
			}
			for (int i = 0; i < triangles.Length; i++)
			{
				for (int k = 0; k < 3; k++)
				{
					Assert.IsTrue(triangles[i][k] >= 0, "triangles[i][k] < 0");
					Assert.IsTrue(triangles[i][k] < vertices.Length, "triangles[i][k] >= vertices.Length");
				}
			}
		}

		// Each triangle -> 4 (corner, corner-mid, corner-mid x3 + middle), shared midpoints, same normal/colour.
		public TriangleMesh SubDivided()
		{
			List<Vertex> newVertices = new List<Vertex>(vertices);
			Dictionary<(int, int), int> midPoints = new Dictionary<(int, int), int>();
			Triangle[] result = new Triangle[triangles.Length * 4];
			for (int i = 0; i < triangles.Length; i++)
			{
				Triangle t = triangles[i];
				Triangle middle = t;
				middle.vA = Mid(t.vA, t.vB, midPoints, newVertices);
				middle.vB = Mid(t.vB, t.vC, midPoints, newVertices);
				middle.vC = Mid(t.vC, t.vA, midPoints, newVertices);
				result[i * 4] = middle;
				for (int key = 0; key < 3; key++)
				{
					Triangle corner = t;
					corner[key] = t[key];
					corner[(key + 1) % 3] = Mid(t[key], t[(key + 1) % 3], midPoints, newVertices);
					corner[(key + 2) % 3] = Mid(t[key], t[(key + 2) % 3], midPoints, newVertices);
					result[i * 4 + 1 + key] = corner;
				}
			}
			return new TriangleMesh(newVertices.ToArray(), result);
		}

		private static int Mid(int a, int b, Dictionary<(int, int), int> midPoints, List<Vertex> vertices)
		{
			if (!midPoints.ContainsKey((a, b)))
			{
				if (midPoints.TryGetValue((b, a), out int existing))
				{
					midPoints[(a, b)] = existing;
				}
				else
				{
					midPoints[(a, b)] = vertices.Count;
					vertices.Add(new Vertex { pos = (vertices[a].pos + vertices[b].pos) * 0.5f });
				}
			}
			return midPoints[(a, b)];
		}

		// Three unshared vertices per triangle (flat normals), uv = palette cell centre, 32-bit indices.
		public Mesh ToMesh()
		{
			int count = triangles.Length * 3;
			Mesh.MeshDataArray dataArray = Mesh.AllocateWritableMeshData(1);
			Mesh.MeshData data = dataArray[0];
			NativeArray<VertexAttributeDescriptor> layout = new NativeArray<VertexAttributeDescriptor>(3, Allocator.Temp);
			layout[0] = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3);
			layout[1] = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3);
			layout[2] = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2);
			data.SetVertexBufferParams(count, layout);
			layout.Dispose();
			data.SetIndexBufferParams(count, IndexFormat.UInt32);
			// Interleaved layout: position (3), normal (3), uv (2) floats per vertex.
			NativeArray<float> floats = data.GetVertexData<float>();
			NativeArray<uint> outIndices = data.GetIndexData<uint>();
			float3 min = new float3(float.PositiveInfinity);
			float3 max = new float3(float.NegativeInfinity);
			for (int t = 0; t < triangles.Length; t++)
			{
				Triangle triangle = triangles[t];
				float2 uv = ((float2)triangle.paletteColor + 0.5f) * 0.125f;
				for (int k = 0; k < 3; k++)
				{
					int v = t * 3 + k;
					outIndices[v] = (uint)v;
					int o = v * 8;
					float3 position = vertices[triangle[k]].pos;
					min = math.min(min, position);
					max = math.max(max, position);
					floats[o] = position.x;
					floats[o + 1] = position.y;
					floats[o + 2] = position.z;
					floats[o + 3] = triangle.normal.x;
					floats[o + 4] = triangle.normal.y;
					floats[o + 5] = triangle.normal.z;
					floats[o + 6] = uv.x;
					floats[o + 7] = uv.y;
				}
			}
			Bounds bounds = count > 0 ? new Bounds((min + max) * 0.5f, max - min) : default;
			data.subMeshCount = 1;
			data.SetSubMesh(0, new SubMeshDescriptor(0, count) { bounds = bounds, vertexCount = count }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
			Mesh mesh = new Mesh { name = "Triangle Mesh" };
			Mesh.ApplyAndDisposeWritableMeshData(dataArray, mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
			mesh.bounds = bounds;
			return mesh;
		}
	}
}
