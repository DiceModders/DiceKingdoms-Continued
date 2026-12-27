using UnityEngine;

namespace DiceKingdoms.Interface
{
	public class Ripple : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private ParticleSystem particles;

		public void Emit()
		{
			particles.Emit(1);
		}
	}
}
