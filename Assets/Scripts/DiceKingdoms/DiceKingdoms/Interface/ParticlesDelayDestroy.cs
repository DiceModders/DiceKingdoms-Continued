using Unity.Collections;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Pooled particles: when freed while still alive, the live particles move to a copy under TempEffects that frees
	// itself once they are gone, so effects never pop out.
	public class ParticlesDelayDestroy : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private ParticleSystem particleSystem;

		private bool isReplacement;

		protected void Start()
		{
			if (isReplacement)
			{
				return;
			}
			Pool.RegisterOnAllocate(transform, OnAllocate);
			Pool.RegisterOnFree(transform, OnFree);
		}

		protected void Update()
		{
			if (Pool.IsPooled(this))
			{
				if (!particleSystem.IsAlive())
				{
					Pool.Free(this);
				}
				return;
			}
			if (particleSystem.IsAlive() && (particleSystem.particleCount != 0 || particleSystem.emission.enabled))
			{
				return;
			}
			particleSystem.gameObject.SetActive(false);
		}

		private void OnAllocate()
		{
			particleSystem.Play();
		}

		// Mesh-shaped emitters become boxes on the copy (the mesh references belong to the freed object).
		private void OnFree()
		{
			if (particleSystem == null || !particleSystem.IsAlive())
			{
				return;
			}
			NativeArray<ParticleSystem.Particle> particles = new NativeArray<ParticleSystem.Particle>(particleSystem.particleCount, Allocator.Temp);
			particleSystem.GetParticles(particles);
			Transform parent = TempEffects.Instance == null ? null : TempEffects.Instance.transform;
			ParticlesDelayDestroy replacement = Pool.Allocate(this, transform.position, transform.rotation, parent);
			ParticleSystemShapeType shapeType = particleSystem.shape.shapeType;
			if (shapeType == ParticleSystemShapeType.Mesh || shapeType == ParticleSystemShapeType.MeshRenderer || shapeType == ParticleSystemShapeType.SkinnedMeshRenderer)
			{
				ParticleSystem.ShapeModule shape = replacement.particleSystem.shape;
				shape.shapeType = ParticleSystemShapeType.Box;
				shape.mesh = null;
				shape.meshRenderer = null;
				shape.skinnedMeshRenderer = null;
			}
			replacement.particleSystem.SetParticles(particles);
			replacement.particleSystem.Stop();
			replacement.isReplacement = true;
			particles.Dispose();
		}
	}
}
