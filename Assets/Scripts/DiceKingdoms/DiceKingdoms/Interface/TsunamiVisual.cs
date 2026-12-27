using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// The wave (its body is moved by the prefab's animation): the wave sound follows the body; freed after 4 s.
	public class TsunamiVisual : MonoBehaviour
	{
		private const float LIFETIME = 4f;

		[Header("References")]
		[SerializeField]
		private Transform body;

		[Header("Sounds")]
		[SerializeField]
		private Sound sound;

		private AudioSources audioSources;

		private AudioSources.AllocatedSource source;

		private float timeStart;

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
				source = audioSources.Play(sound, body.position);
			}
			timeStart = Time.time;
		}

		protected void Update()
		{
			source.Position = body.position;
			if (Time.time - timeStart >= LIFETIME)
			{
				Pool.Free(this);
			}
		}
	}
}
