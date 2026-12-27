using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Satanism effect: sound at its position and particles on allocation, freed when the particles are done.
	public class SatanismVisual : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private ParticleSystem particles;

		[Header("Sounds")]
		[SerializeField]
		private Sound sound;

		private AudioSources audioSources;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
		}

		protected void Start()
		{
			Pool.RegisterOnAllocate(transform, OnAllocate);
		}

		private void OnAllocate()
		{
			if (audioSources != null)
			{
				audioSources.Play(sound, transform.position);
			}
			if (particles != null)
			{
				particles.gameObject.SetActive(true);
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
