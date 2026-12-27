using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Fire over a building (Fire disaster): emitter shape = bounds of the building's renderers (inhabitants and
	// particle systems skipped) at ground level, burst = tiles x 5, fire sound at the bounds centre fading in and out
	// over soundFade; freed once duration has passed and the particles are gone.
	public class FireVisual : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private ParticleSystem particles;

		[Header("Sound")]
		[SerializeField]
		private Sound sound;

		[SerializeField]
		[Header("Constants")]
		private float duration;

		[SerializeField]
		private float soundFade;

		private AudioSources audioSources;

		private float startTime;

		private AudioSources.AllocatedSource soundSource;

		private static readonly List<Renderer> Renderers = new List<Renderer>();

		protected void Awake()
		{
			audioSources = AudioSources.instance;
		}

		public void Init(Building target, BuildingVisual targetVisual)
		{
			particles.gameObject.SetActive(true);
			ParticleSystem.ShapeModule shape = particles.shape;
			Transform t = transform;
			t.position = Vector3.zero;
			t.rotation = Quaternion.identity;
			Bounds bounds = new Bounds(targetVisual.transform.position, Vector3.zero);
			targetVisual.GetComponentsInChildren(Renderers);
			for (int i = 0; i < Renderers.Count; i++)
			{
				Renderer renderer = Renderers[i];
				if (renderer.GetComponentInParent<InhabitantVisual>() != null || renderer.GetComponentInParent<ParticleSystem>() != null)
				{
					continue;
				}
				bounds.Encapsulate(renderer.bounds);
			}
			Renderers.Clear();
			Vector3 center = bounds.center;
			Vector3 size = bounds.size;
			shape.position = new Vector3(center.x, 0f, center.z);
			shape.scale = new Vector3(size.x, size.z, 1f);
			ParticleSystem.EmissionModule emission = particles.emission;
			ParticleSystem.Burst burst = emission.GetBurst(0);
			burst.count = target.type.localPositions.Length * 5;
			emission.SetBurst(0, burst);
			if (audioSources != null)
			{
				soundSource = audioSources.Play(sound, center);
				soundSource.Volume = 0f;
			}
			startTime = Time.time;
		}

		protected void Update()
		{
			float now = Time.time;
			float fadeIn = Mathf.Clamp01((now - startTime) / soundFade);
			float fadeOut = Mathf.Clamp01((duration + startTime - now) / soundFade);
			soundSource.Volume = fadeOut * fadeIn;
			if (now - startTime < duration)
			{
				return;
			}
			if (particles != null && particles.IsAlive())
			{
				return;
			}
			Pool.Free(this);
		}
	}
}
