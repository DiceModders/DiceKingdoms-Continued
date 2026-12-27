using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Utility.Generation;

namespace DiceKingdoms.Interface
{
	// Dashed 3D line along localPositions: one square-section box per dash, bent boxes across corners.
	[RequireComponent(typeof(MeshFilter))]
	public class LineMesh : MonoBehaviour
	{
		private struct PathPoint
		{
			public int segment;

			public float lengthOffset;
		}

		[Header("Path")]
		public List<float3> localPositions;

		public int2 paletteColor;

		private List<float> lengths;

		private float length;

		[SerializeField]
		[Header("Constants")]
		private float width;

		[SerializeField]
		private float dotted;

		[SerializeField]
		private float period;

		[SerializeField]
		private bool roundPeriod;

		private const float EPSILON = 0.05f;

		private Mesh generatedMesh;

		private readonly List<TriangleMesh.Vertex> vertices = new List<TriangleMesh.Vertex>();

		private readonly List<TriangleMesh.Triangle> triangles = new List<TriangleMesh.Triangle>();

		private readonly List<float3> insides = new List<float3>();

		protected void Awake()
		{
			localPositions = new List<float3>();
			lengths = new List<float>();
		}

		// Not in the original: the previous generated mesh is destroyed instead of leaked.
		protected void OnDestroy()
		{
			if (generatedMesh != null)
			{
				Destroy(generatedMesh);
			}
		}

		private void ComputeLengths()
		{
			lengths.Clear();
			length = 0f;
			for (int i = 0; i + 1 < localPositions.Count; i++)
			{
				float segment = math.distance(localPositions[i + 1], localPositions[i]);
				lengths.Add(segment);
				length += segment;
			}
		}

		// Dashes of (1 - dotted) * period with gaps of dotted * period (period rounded to fit the length if asked).
		[ContextMenu("Test - Generate")]
		public void Generate()
		{
			ComputeLengths();
			vertices.Clear();
			triangles.Clear();
			insides.Clear();
			float p = roundPeriod ? length / math.max(math.round(length / period), 1f) : period;
			PathPoint start = default;
			while (true)
			{
				start.lengthOffset += dotted * 0.5f * p;
				while (start.segment < lengths.Count && start.lengthOffset > lengths[start.segment] - p * EPSILON)
				{
					start.lengthOffset -= lengths[start.segment];
					start.segment++;
				}
				if (start.segment >= lengths.Count)
				{
					break;
				}
				float end = (1f - dotted) * p + start.lengthOffset;
				while (start.segment < lengths.Count && end > lengths[start.segment] + p * EPSILON)
				{
					AddCube(start, new PathPoint { segment = start.segment + 1, lengthOffset = 0f });
					end -= lengths[start.segment];
					start.segment++;
					start.lengthOffset = 0f;
				}
				AddCube(start, new PathPoint { segment = start.segment, lengthOffset = end });
				start.lengthOffset = dotted * 0.5f * p + end;
			}
			TriangleMesh mesh = new TriangleMesh(vertices.ToArray(), triangles.ToArray());
			for (int i = 0; i < mesh.triangles.Length; i++)
			{
				mesh.triangles[i].SetNormalAwayFrom(insides[i]);
			}
			Mesh result = mesh.ToMesh();
			GetComponent<MeshFilter>().sharedMesh = result;
			if (generatedMesh != null)
			{
				Destroy(generatedMesh);
			}
			generatedMesh = result;
		}

		private int AddVertex(float3 p)
		{
			vertices.Add(new TriangleMesh.Vertex { pos = p });
			return vertices.Count - 1;
		}

		private void AddQuad(int vA, int vB, int vC, int vD, int2 paletteColor, float3 inside)
		{
			triangles.Add(new TriangleMesh.Triangle { vA = vA, vB = vB, vC = vC, paletteColor = paletteColor });
			insides.Add(inside);
			triangles.Add(new TriangleMesh.Triangle { vA = vA, vB = vC, vC = vD, paletteColor = paletteColor });
			insides.Add(inside);
		}

		// Square section at a path point; at a corner (offset < 0.05) it follows the bisector, widened to keep the width.
		private (int, int, int, int, float3) AddCubeFace(PathPoint p)
		{
			float3 direction;
			float scale = 1f;
			int index = p.segment;
			if (index == lengths.Count)
			{
				direction = math.normalize(localPositions[index] - localPositions[index - 1]);
			}
			else if (index == 0 || p.lengthOffset >= EPSILON)
			{
				direction = math.normalize(localPositions[index + 1] - localPositions[index]);
			}
			else
			{
				float3 before = math.normalize(localPositions[index] - localPositions[index - 1]);
				float3 after = math.normalize(localPositions[index + 1] - localPositions[index]);
				direction = math.normalize(before + after);
				scale = 1f / math.dot(direction, before);
			}
			float3 side = math.normalize(new float3(-direction.z, 0f, direction.x));
			float3 up = math.normalize(math.cross(side, direction));
			float segmentLength = index < lengths.Count ? lengths[index] : 0f;
			float3 center = localPositions[index] + direction * math.max(0f, math.min(segmentLength, p.lengthOffset));
			float w = scale * width;
			int a = AddVertex(center + w * (up + side));
			int b = AddVertex(center + w * (side - up));
			int c = AddVertex(center + w * (-side - up));
			int d = AddVertex(center + w * (-side + up));
			return (a, b, c, d, center);
		}

		private void AddCube(PathPoint start, PathPoint end)
		{
			(int a0, int a1, int a2, int a3, float3 ca) = AddCubeFace(start);
			(int b0, int b1, int b2, int b3, float3 cb) = AddCubeFace(end);
			float3 inside = (ca + cb) * 0.5f;
			AddQuad(a0, a1, a2, a3, paletteColor, inside);
			AddQuad(a0, a1, b1, b0, paletteColor, inside);
			AddQuad(a1, a2, b2, b1, paletteColor, inside);
			AddQuad(a2, a3, b3, b2, paletteColor, inside);
			AddQuad(a3, a0, b0, b3, paletteColor, inside);
			AddQuad(b0, b1, b2, b3, paletteColor, inside);
		}
	}
}
