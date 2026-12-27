using JetBrains.Annotations;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Fixed pool of AudioSources (children of this object). Play takes the first idle source; an
	/// <see cref="AllocatedSource"/> stays valid until that source is reused (ticket check).
	/// </summary>
	public class AudioSources : MonoBehaviour
	{
		public class PooledSource
		{
			public readonly AudioSource audioSource;

			public long CurrentTicket { get; private set; }

			public PooledSource(AudioSource audioSource)
			{
				this.audioSource = audioSource;
				CurrentTicket = -1;
			}

			public void NextTicket()
			{
				CurrentTicket++;
			}
		}

		/// <summary>Handle on a playing sound; Volume and Pitch are relative to the values rolled at Play.</summary>
		public readonly struct AllocatedSource
		{
			private readonly PooledSource pooledSource;

			private readonly long ticket;

			private readonly float initialVolume;

			private readonly float initialPitch;

			public static readonly AllocatedSource noop;

			private bool Owned => pooledSource != null && pooledSource.CurrentTicket == ticket;

			public bool IsActive => Owned && pooledSource.audioSource.isPlaying;

			public float Volume
			{
				get
				{
					return IsActive ? pooledSource.audioSource.volume / initialVolume : 0f;
				}
				set
				{
					if (IsActive)
						pooledSource.audioSource.volume = value * initialVolume;
				}
			}

			public float Pitch
			{
				set
				{
					if (IsActive)
						pooledSource.audioSource.pitch = value * initialPitch;
				}
			}

			public float3 Position
			{
				set
				{
					if (IsActive)
						pooledSource.audioSource.transform.position = value;
				}
			}

			public AllocatedSource(PooledSource pooledSource)
			{
				this.pooledSource = pooledSource;
				ticket = pooledSource.CurrentTicket;
				initialVolume = pooledSource.audioSource.volume;
				initialPitch = pooledSource.audioSource.pitch;
			}

			public void Stop()
			{
				if (IsActive)
					pooledSource.audioSource.Stop();
			}
		}

		[Header("References")]
		[SerializeField]
		private AudioSource audioSourcePrefab;

		[Header("Constants")]
		[SerializeField]
		private int poolSize;

		private PooledSource[] pool;

		private Unity.Mathematics.Random random;

		public static AudioSources instance;

		protected void Awake()
		{
			pool = new PooledSource[poolSize];
			for (int i = 0; i < poolSize; i++)
				pool[i] = InstantiateAudioSource(string.Format("Audio Source {0}", i));
			// Raw state as in the original (no constructor step).
			random = new Unity.Mathematics.Random { state = 0xDAE6B4u };
			instance = this;
		}

		private PooledSource InstantiateAudioSource(string name)
		{
			AudioSource source = Instantiate(audioSourcePrefab, transform);
			source.name = name;
			return new PooledSource(source);
		}

		[CanBeNull]
		private PooledSource Available()
		{
			for (int i = 0; i < pool.Length; i++)
			{
				if (!pool[i].audioSource.isPlaying)
					return pool[i];
			}
			return null;
		}

		/// <summary>
		/// Plays a random clip of the sound with random pitch/volume in its ranges; 2D without a position,
		/// fully 3D at the position otherwise. Returns noop when every source is busy or the sound has no clip.
		/// </summary>
		public AllocatedSource Play(Sound sound, Vector3? positionOpt)
		{
			PooledSource pooled = Available();
			if (pooled == null)
			{
				Debug.LogError("No audio source available.");
				return AllocatedSource.noop;
			}
			if (sound == null || sound.clips == null || sound.clips.Length == 0)
				return AllocatedSource.noop;
			pooled.NextTicket();
			AudioSource source = pooled.audioSource;
			source.spatialBlend = positionOpt.HasValue ? 1f : 0f;
			source.transform.position = positionOpt ?? Vector3.zero;
			// Roll order kept: pitch, volume, clip.
			source.pitch = random.NextFloat(sound.minPitch, sound.maxPitch);
			source.volume = random.NextFloat(sound.minVolume, sound.maxVolume);
			source.loop = sound.loop;
			source.outputAudioMixerGroup = sound.mixerGroup;
			source.clip = sound.clips[random.NextInt(sound.clips.Length)];
			source.Play();
			return new AllocatedSource(pooled);
		}

		public void StopAll()
		{
			for (int i = 0; i < pool.Length; i++)
				pool[i].audioSource.Stop();
		}
	}
}
