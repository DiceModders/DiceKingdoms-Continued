using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Floats an object on the animated water: height at its position, pitch/roll from the slope over length/width.
	public class FollowWater : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Material waterMaterial;

		[Header("Parameters")]
		[SerializeField]
		private float waterBaseAltitude;

		[SerializeField]
		private float2 sampleOffset;

		[SerializeField]
		private float length;

		[SerializeField]
		private float width;

		[SerializeField]
		private float amplifyRotation;

		private WaterAltitude.Parameters waterAltitudeParameters;

		protected void Awake()
		{
			waterAltitudeParameters = WaterAltitude.Parameters.FromMaterial(waterMaterial);
		}

		protected void Update()
		{
			// The material values are read every frame like the original (they may be animated).
			waterAltitudeParameters = WaterAltitude.Parameters.FromMaterial(waterMaterial);
			Vector3 position = transform.position;
			float2 sample = new float2(position.x, position.z) + sampleOffset;
			WaterAltitude.Float(in waterAltitudeParameters, Time.timeSinceLevelLoad, in sample, length, width, out float height, out float pitch, out float roll);
			math.sincos(amplifyRotation * pitch * 0.5f, out float sx, out float cx);
			math.sincos(roll * amplifyRotation * 0.5f, out float sz, out float cz);
			transform.position = new Vector3(position.x, height + waterBaseAltitude, position.z);
			transform.localRotation = new Quaternion(cz * sx, sz * sx, cx * sz, cz * cx);
		}
	}
}
