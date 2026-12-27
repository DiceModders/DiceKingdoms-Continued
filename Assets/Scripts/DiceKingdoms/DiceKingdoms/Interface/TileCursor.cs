using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// 3D outline of a set of tiles (building footprint, selection): one pooled edge part per tile side that has no
	// neighbouring tile in the set. The tiles are kept in a maxSize x maxSize layer relative to their minimum corner.
	public class TileCursor : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private TileCursorPart partPrefab;

		[SerializeField]
		private Transform visualHolder;

		[SerializeField]
		[Header("Parameters")]
		private int maxSize;

		private int2 localTileLayerOrigin;

		private IslandGrid.Layer<bool> tileLayer;

		private List<TileCursorPart> cursorParts;

		[SerializeField]
		private Color color;

		private float phase;

		// Rebuild: number of set tiles in tileLayer (the original counted the whole layer on every call).
		private int tileCount;

		public Color Color
		{
			get => color;
			set
			{
				color = value;
				for (int i = 0; i < cursorParts.Count; i++)
				{
					cursorParts[i].Color = value;
				}
			}
		}

		protected void Awake()
		{
			phase = UnityEngine.Random.value;
			tileLayer = new IslandGrid.Layer<bool>(new int2(maxSize, maxSize));
			cursorParts = new List<TileCursorPart>();
		}

		public void SetTiles(int2[] localPositions)
		{
			int2 origin = new int2(int.MaxValue, int.MaxValue);
			for (int i = 0; i < localPositions.Length; i++)
			{
				origin = math.min(origin, localPositions[i]);
			}
			if (origin.Equals(localTileLayerOrigin))
			{
				// Same tiles as now: nothing to rebuild.
				bool same = true;
				for (int i = 0; i < localPositions.Length; i++)
				{
					if (!tileLayer[localPositions[i] - origin])
					{
						same = false;
						break;
					}
				}
				if (same && tileCount == localPositions.Length)
				{
					return;
				}
			}
			else
			{
				localTileLayerOrigin = origin;
			}
			Reset();
			for (int i = 0; i < localPositions.Length; i++)
			{
				int2 local = localPositions[i] - origin;
				if (tileLayer.IsWithin(local) && !tileLayer[local])
				{
					tileCount++;
				}
				tileLayer[local] = true;
			}
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int i = 0; i < localPositions.Length; i++)
			{
				int2 position = localPositions[i];
				for (int o = 0; o < orientations.Length; o++)
				{
					GridTransform.Orientation orientation = orientations[o];
					if (tileLayer[position + orientation.Direction - origin])
					{
						continue;
					}
					TileCursorPart part = Pool.Allocate(partPrefab, visualHolder);
					part.Phase = phase;
					Transform partTransform = part.transform;
					partTransform.localPosition = new Vector3(position.x, 0f, position.y);
					partTransform.localRotation = Quaternion.AngleAxis(orientation.Angle, Vector3.down);
					part.Color = color;
					cursorParts.Add(part);
				}
			}
		}

		public void Reset()
		{
			for (int i = 0; i < cursorParts.Count; i++)
			{
				Pool.Free(cursorParts[i]);
			}
			cursorParts.Clear();
			tileLayer.Fill(false);
			tileCount = 0;
		}
	}
}
