using System.Collections.Generic;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Lightning bolt: chain of bones (root, then first child each time). Randomize gives each bone a random local tilt
	// of +-90 deg on x and z, retried up to 256 times until the next bone is not lower and its sideways offset from
	// the root (perpendicular to up) is within min(maxDistance, half its height). Re-randomized every randomizePeriod,
	// freed after duration.
	public class LightningVisual : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Transform root;

		[SerializeField]
		private ParticleSystem particles;

		[Header("Sounds")]
		[SerializeField]
		private Sound sound;

		[SerializeField]
		[Header("Constants")]
		private float maxDistance;

		[SerializeField]
		private float randomizePeriod;

		public float duration;

		private List<Transform> bones;

		private float timeStart;

		private float lastRandomize;

		private AudioSources audioSources;

		[ContextMenu("Awake")]
		protected void Awake()
		{
			bones = new List<Transform>();
			Transform bone = root;
			while (bone != null)
			{
				bones.Add(bone);
				if (bone.childCount == 0)
				{
					break;
				}
				bone = bone.GetChild(0);
			}
			audioSources = AudioSources.instance;
		}

		protected void Start()
		{
			Pool.RegisterOnAllocate(transform, OnAllocate);
		}

		protected void Update()
		{
			if (Time.time - lastRandomize >= randomizePeriod)
			{
				Randomize();
			}
			if (Time.time - timeStart >= duration)
			{
				Pool.Free(this);
			}
		}

		private void OnAllocate()
		{
			Randomize();
			timeStart = Time.time;
			if (audioSources != null)
			{
				audioSources.Play(sound, transform.position);
			}
			if (particles != null)
			{
				particles.gameObject.SetActive(true);
				particles.Play();
			}
		}

		[ContextMenu("Randomize")]
		private void Randomize()
		{
			Vector3 up = transform.up;
			for (int i = 0; i < bones.Count - 1; i++)
			{
				Transform bone = bones[i];
				Transform next = bones[i + 1];
				for (int attempt = 0; attempt < 256; attempt++)
				{
					float x = (Random.value - 0.5f) * 180f;
					float z = (Random.value - 0.5f) * 180f;
					bone.localRotation = Quaternion.Euler(x, 0f, z);
					Vector3 nextPosition = next.position;
					if (nextPosition.y < bone.position.y)
					{
						continue;
					}
					Vector3 rootPosition = root.position;
					Vector3 sideways = Vector3.ProjectOnPlane(nextPosition - rootPosition, up);
					float limit = Mathf.Min(maxDistance, (nextPosition.y - rootPosition.y) * 0.5f);
					if (sideways.sqrMagnitude <= limit * limit)
					{
						break;
					}
				}
			}
			lastRandomize = Time.time;
		}

		[ContextMenu("Reset")]
		private void Reset()
		{
			if (bones == null)
			{
				return;
			}
			for (int i = 0; i < bones.Count; i++)
			{
				bones[i].rotation = Quaternion.identity;
			}
		}
	}
}
