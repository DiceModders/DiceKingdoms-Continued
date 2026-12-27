using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	// Nature model with variants per connection pattern (E, N, W, S): shows the variant matching the connections in
	// one of the four rotations and turns the model to it.
	public class NatureVisualConnect : MonoBehaviour
	{
		private bool4 connected;

		private NatureVisualConnectInstance[] instances;

		private NatureVisualConnectInstance currentInstance;

		protected void Awake()
		{
			instances = GetComponentsInChildren<NatureVisualConnectInstance>();
			for (int i = 0; i < instances.Length; i++)
			{
				instances[i].gameObject.SetActive(false);
			}
		}

		protected void OnEnable()
		{
			connected = false;
			UpdateVisual();
		}

		private void UpdateVisual()
		{
			if (currentInstance != null)
			{
				currentInstance.gameObject.SetActive(false);
			}
			currentInstance = null;
			GridTransform.Orientation[] orientations = GridTransform.Orientation.VALUES;
			for (int o = 0; o < orientations.Length; o++)
			{
				GridTransform.Orientation orientation = orientations[o];
				bool4 rotated = RotateConnect(connected, orientation);
				for (int i = 0; i < instances.Length; i++)
				{
					NatureVisualConnectInstance instance = instances[i];
					if (math.all(rotated == instance.connections))
					{
						instance.gameObject.SetActive(true);
						currentInstance = instance;
						Transform t = transform;
						t.localRotation = Quaternion.AngleAxis(-((int)orientation.value * 90), t.up);
						t.localScale = Vector3.one;
						return;
					}
				}
			}
		}

		public void SetConnected(bool value, GridTransform.Orientation orientation)
		{
			connected[(int)orientation.value] = value;
			UpdateVisual();
		}

		// All four sides at once (E, N, W, S), one visual update (IslandGrid.StormDisaster).
		public void SetConnected(bool4 value)
		{
			connected = value;
			UpdateVisual();
		}

		// result[i] = connect[(i + orientation) mod 4].
		public static bool4 RotateConnect(bool4 connect, GridTransform.Orientation orientation)
		{
			bool4 result = false;
			for (int i = 0; i < 4; i++)
			{
				result[i] = connect[(i + (int)orientation.value) & 3];
			}
			return result;
		}
	}
}
