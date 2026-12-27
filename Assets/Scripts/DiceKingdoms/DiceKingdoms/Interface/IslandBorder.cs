using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Interface
{
	// Dashed owner-coloured border around the island: the land bounding box grown by 'distance', with each corner cut
	// where its bisector first reaches a land tile.
	[RequireComponent(typeof(LineMesh))]
	public class IslandBorder : MonoBehaviour
	{
		[Header("Constants")]
		[SerializeField]
		private float distance;

		[Header("References")]
		[SerializeField]
		private IslandGrid islandGrid;

		private LineMesh lineMesh;

		protected void Awake()
		{
			lineMesh = GetComponent<LineMesh>();
		}

		public void Generate()
		{
			lineMesh.localPositions.Clear();
			float2 min = new float2(float.PositiveInfinity);
			float2 max = new float2(float.NegativeInfinity);
			foreach (int2 tile in islandGrid.Positions)
			{
				if (islandGrid.Ground(tile) == GroundTile.WATER)
				{
					continue;
				}
				float2 p = (float2)tile + 0.5f;
				min = math.min(min, p);
				max = math.max(max, p);
			}
			float2 c0 = min - distance;
			float2 c2 = max + distance;
			Corner4 corners = new Corner4(c0, new float2(c2.x, c0.y), c2, new float2(c0.x, c2.y));
			for (int i = 0; i < 4; i++)
			{
				float2 corner = corners[(i + 1) % 4];
				float2 a = math.normalize(corners[i % 4] - corner);
				float2 b = math.normalize(corners[(i + 2) % 4] - corner);
				float2 bisector = a + b;
				float bisectorLength = math.length(bisector);
				float nearest = float.PositiveInfinity;
				foreach (int2 tile in islandGrid.Positions)
				{
					if (islandGrid.Ground(tile) == GroundTile.WATER)
					{
						continue;
					}
					float2 p = (float2)tile + 0.5f;
					nearest = math.min(nearest, math.dot(p - corner, bisector / bisectorLength));
				}
				float cut = nearest / bisectorLength;
				lineMesh.localPositions.Add((corner + a * cut).X0Y());
				lineMesh.localPositions.Add((corner + b * cut).X0Y());
			}
			lineMesh.localPositions.Add(lineMesh.localPositions[0]);
			lineMesh.paletteColor = islandGrid.island.Owner.Color.PaletteColor;
			lineMesh.Generate();
		}

		private readonly struct Corner4
		{
			private readonly float2 c0;

			private readonly float2 c1;

			private readonly float2 c2;

			private readonly float2 c3;

			public Corner4(float2 c0, float2 c1, float2 c2, float2 c3)
			{
				this.c0 = c0;
				this.c1 = c1;
				this.c2 = c2;
				this.c3 = c3;
			}

			public float2 this[int index] => index == 0 ? c0 : index == 1 ? c1 : index == 2 ? c2 : c3;
		}
	}
}
