using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Audio listener: on the ground point the camera looks at, raised by heightFactor x the camera height above it,
	// turned like the camera (so near sounds stay loud when zoomed out).
	public class ListenerMovement : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Camera camera;

		[SerializeField]
		private LayerMask groundLayer;

		[Header("Constants")]
		[SerializeField]
		private float heightFactor;

		protected void Update()
		{
			Transform cameraTransform = camera.transform;
			Vector3 cameraPosition = cameraTransform.position;
			Vector3 position;
			if (Physics.Raycast(cameraPosition, cameraTransform.forward, out RaycastHit hit, float.PositiveInfinity, groundLayer))
			{
				Vector3 point = hit.point;
				position = point + Vector3.Project(cameraPosition - point, Vector3.up) * heightFactor;
			}
			else
			{
				position = cameraPosition;
			}
			transform.SetPositionAndRotation(position, cameraTransform.rotation);
		}
	}
}
