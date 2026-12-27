using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Physics figure that replaces a dead unit or inhabitant (pooled under TempEffects).
	public class Ragdoll : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Rigidbody forceReceiver;

		private ColoredPaperUtils coloredPaper;

		// Rebuild: the bodies, for the teleport after posing.
		private Rigidbody[] bodies;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		// Rebuild: the rigidbody the creator pushes (original: field read directly).
		internal Rigidbody ForceReceiver => forceReceiver;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
			bodies = GetComponentsInChildren<Rigidbody>(true);
		}

		public void ApplyForceImpulse(float3 impulse)
		{
			forceReceiver.AddForce(impulse, ForceMode.Impulse);
		}

		// Rebuild: after the figure's pose was copied onto the transforms, every body is moved there through the
		// physics engine (a teleport) and starts at rest. The bodies are interpolated; posed only through their
		// transforms, a new instance (created active under the pool holder at the world origin) or a reused one was
		// drawn travelling from its previous physics pose to the figure for a step - bodies flying across the screen.
		internal void Teleport()
		{
			for (int i = 0; i < bodies.Length; i++)
			{
				Rigidbody body = bodies[i];
				body.transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
				body.position = position;
				body.rotation = rotation;
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
			}
		}
	}
}
