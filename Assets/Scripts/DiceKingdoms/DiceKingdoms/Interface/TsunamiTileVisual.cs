using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Splash on one tile hit by the tsunami; freed when the particles are done.
	public class TsunamiTileVisual : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private ParticleSystem particles;

		protected void Start()
		{
			Pool.RegisterOnAllocate(transform, OnAllocate);
		}

		private void OnAllocate()
		{
			if (particles != null)
			{
				particles.gameObject.SetActive(true);
				particles.Play();
			}
		}

		protected void Update()
		{
			if (particles != null && particles.IsAlive())
			{
				return;
			}
			Pool.Free(this);
		}
	}
}
