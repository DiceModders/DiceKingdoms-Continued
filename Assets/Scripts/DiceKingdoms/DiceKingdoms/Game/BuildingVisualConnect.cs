using UnityEngine;

namespace DiceKingdoms.Game
{
	// Wall pieces: per side a "connected" and a "disconnected" model, shown by whether the neighbour is a fortification.
	public class BuildingVisualConnect : BuildingVisual
	{
		public Transform eastDisconnected;

		public Transform eastConnected;

		private Transform[] connected;

		private Transform[] disconnected;

		protected override void Awake()
		{
			base.Awake();
			Init();
		}

		// The east models are copied and turned for the other sides (orientation * 90 deg about down).
		private void Init()
		{
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			disconnected = new Transform[orientations.Length];
			connected = new Transform[orientations.Length];
			for (int i = 0; i < orientations.Length; i++)
			{
				GridTransform.Orientation orientation = orientations[i];
				if (orientation.Equals(GridTransform.Orientation.EAST))
				{
					disconnected[i] = eastDisconnected;
					connected[i] = eastConnected;
				}
				else
				{
					disconnected[i] = Instantiate(eastDisconnected, eastDisconnected.parent);
					connected[i] = Instantiate(eastConnected, eastConnected.parent);
					Quaternion turn = Quaternion.AngleAxis((int)orientation.value * 90, Vector3.down);
					disconnected[i].rotation = turn * disconnected[i].rotation;
					connected[i].rotation = turn * connected[i].rotation;
				}
				connected[i].name = string.Format("Connected {0}", orientation);
				disconnected[i].name = string.Format("Disconnected {0}", orientation);
				SetConnected(orientation, false);
			}
		}

		public void SetConnected(GridTransform.Orientation orientation, bool isConnected)
		{
			int index = (int)orientation.value;
			connected[index].gameObject.SetActive(isConnected);
			disconnected[index].gameObject.SetActive(!isConnected);
		}

		// Connected towards each world side whose neighbouring tile holds a fortification building.
		public override void Apply(Building building, IslandGrid grid, bool preview = false)
		{
			base.Apply(building, grid, preview);
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int i = 0; i < orientations.Length; i++)
			{
				GridTransform.Orientation orientation = orientations[i];
				Unity.Mathematics.int2 neighbor = building.transform.position + new Unity.Mathematics.int2(orientation.Cos, orientation.Sin);
				bool isConnected = false;
				Building.Id? id = grid.BuildingAt(neighbor);
				if (id.HasValue)
				{
					Building? other = grid.GetBuilding(id.GetValueOrDefault());
					if (other.HasValue)
					{
						isConnected = other.GetValueOrDefault().type.fortification;
					}
				}
				SetConnected(orientation, isConnected);
			}
		}
	}
}
