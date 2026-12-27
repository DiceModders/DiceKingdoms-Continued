using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Tornado: tilted once by `angle` about (forward + left) when allocated; funnel scale grows over scaleDurationHorizontal
	// (x, z) and scaleDurationVertical (y) and shrinks horizontally before the end; the object turns parentSpeed deg/s and
	// the funnel another tornadoSpeed deg/s, both about their OWN up axis (as in the original:
	// rotation * AngleAxis). So the tilt stays fixed and the funnel only spins around itself; turning about world up
	// instead made the tilted funnel sweep around its bottom point. Funnel hidden prematureDeath s before the end;
	// at duration the particles stop and the object is freed once they are all gone.
	public class TornadoVisual : MonoBehaviour
	{
		[Header("Constants")]
		[SerializeField]
		private float parentSpeed;

		[SerializeField]
		private float tornadoSpeed;

		[SerializeField]
		private float duration;

		[SerializeField]
		private float scaleDurationHorizontal;

		[SerializeField]
		private float scaleDurationVertical;

		[SerializeField]
		private float prematureDeath;

		[SerializeField]
		private float angle;

		private float startTime;

		private bool dying;

		[SerializeField]
		[Header("References")]
		private Transform tornado;

		[SerializeField]
		private ParticleSystem[] particleSystems;

		[Header("Sound")]
		[SerializeField]
		private Sound sound;

		private AudioSources audioSources;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
		}

		private void Start()
		{
			Pool.RegisterOnAllocate(transform, OnAllocate);
		}

		private void OnAllocate()
		{
			dying = false;
			startTime = Time.time;
			Transform t = transform;
			t.rotation = t.rotation * Quaternion.AngleAxis(angle, (Vector3.forward + Vector3.left).normalized);
			tornado.localScale = Vector3.zero;
			if (audioSources != null)
			{
				audioSources.Play(sound, null);
			}
			tornado.gameObject.SetActive(true);
			for (int i = 0; i < particleSystems.Length; i++)
			{
				particleSystems[i].gameObject.SetActive(true);
				particleSystems[i].Play();
			}
		}

		protected void Update()
		{
			float now = Time.time;
			float horizontal = Mathf.Min(Mathf.Clamp01((now - startTime) / scaleDurationHorizontal),
				Mathf.Clamp01((duration + startTime - now) / scaleDurationHorizontal));
			float vertical = Mathf.Clamp01((now - startTime) / scaleDurationVertical);
			tornado.localScale = new Vector3(horizontal, vertical, horizontal);
			if (now > startTime + duration - prematureDeath)
			{
				tornado.gameObject.SetActive(false);
			}
			float dt = Time.deltaTime;
			Transform t = transform;
			t.rotation = t.rotation * Quaternion.AngleAxis(parentSpeed * dt, Vector3.up);
			tornado.rotation = tornado.rotation * Quaternion.AngleAxis(tornadoSpeed * dt, Vector3.up);
			if (!dying)
			{
				if (now - startTime >= duration)
				{
					dying = true;
					for (int i = 0; i < particleSystems.Length; i++)
					{
						particleSystems[i].Stop();
					}
				}
				return;
			}
			for (int i = 0; i < particleSystems.Length; i++)
			{
				if (particleSystems[i].IsAlive())
				{
					return;
				}
			}
			Pool.Free(this);
		}
	}
}
