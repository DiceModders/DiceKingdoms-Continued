using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// A model's floating part (EuropeReskin sorcerer tower, the mods' "part float" + "float x y z spin bob period", moved by ModCore's Motion):
	/// turns about the up axis through its pivot and bobs gently. Looks only; runs only while its building is active (pooled copies sleep).
	/// </summary>
	public sealed class ModFloat : MonoBehaviour
	{
		public Vector3 pivot;
		public float spin;
		public float bob;
		public float period = 2f;

		private float time;
		private float angle;

		private void Update()
		{
			float dt = Time.deltaTime;
			time += dt;
			angle = (angle + spin * dt) % 360f;
			float y = period > 0f ? Mathf.Sin(time * 2f * Mathf.PI / period) * bob : 0f;
			transform.localPosition = pivot + new Vector3(0f, y, 0f);
			transform.localRotation = Quaternion.Euler(0f, angle, 0f);
		}
	}
}
