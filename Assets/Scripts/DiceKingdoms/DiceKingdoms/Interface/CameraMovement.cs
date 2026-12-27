using System;
using DiceKingdoms.Game;
using DiceKingdoms.Meta;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Utility;
using Utility.Input;

namespace DiceKingdoms.Interface
{
	// Match camera rig. Free mode: WASD/arrows or the screen border move (speed ~ sqrt(altitude)), wheel zooms along
	// the mouse ray keeping the ground point under the mouse fixed, Space/middle mouse grabs; altitude clamped to
	// [minHeight, maxHeight], horizontal position to a 16:9 box that shrinks with altitude. The viewport (child) is
	// pitched by pitchCurve(altitude). A focus flies the camera to a spot and locks input until it ends.
	public class CameraMovement : MonoBehaviour
	{
		public readonly struct Focus : IEquatable<Focus>
		{
			public float2 Position { get; }

			public float Radius { get; }

			public float EndTime { get; }

			public bool StopAfterEnd { get; }

			public Focus(float2 position, float radius, float endTime, bool stopAfterEnd)
			{
				Position = position;
				Radius = radius;
				EndTime = endTime;
				StopAfterEnd = stopAfterEnd;
			}

			// Whole island in view: centre of the grid, radius = 0.58 x half diagonal.
			public Focus(IslandGrid grid, float duration = 0.5f, bool stopAfterEnd = true)
			{
				float3 center = grid.Center;
				float2 half = new float2(grid.size.x * 0.5f, grid.size.y * 0.5f);
				Position = center.xz;
				Radius = math.sqrt(half.x * half.x + half.y * half.y) * FOCUS_RADIUS_FACTOR;
				EndTime = Time.unscaledTime + duration;
				StopAfterEnd = stopAfterEnd;
			}

			public bool Equals(Focus other)
			{
				return Position.Equals(other.Position) && Radius.Equals(other.Radius) && EndTime.Equals(other.EndTime)
					&& StopAfterEnd == other.StopAfterEnd;
			}

			public override bool Equals(object obj)
			{
				return obj is Focus other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Position, Radius, EndTime, StopAfterEnd);
			}

			public static bool operator ==(Focus left, Focus right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(Focus left, Focus right)
			{
				return !left.Equals(right);
			}
		}

		[Header("References")]
		[SerializeField]
		public Transform viewport;

		[Header("Constants")]
		[SerializeField]
		private float maxHeight;

		[SerializeField]
		private float minHeight;

		[SerializeField]
		private AnimationCurve pitchCurve;

		[SerializeField]
		private float baseHorizontalBound;

		[SerializeField]
		private float moveSpeed;

		[SerializeField]
		private float zoomSpeed;

		[SerializeField]
		private float zoomSmoothing;

		[SerializeField]
		private float mouseMoveSpeed;

		[SerializeField]
		private float mouseMoveSmoothing;

		[SerializeField]
		private float focusDistanceThreshold;

		[Header("Inputs")]
		[SerializeField]
		private InputActionReference grabAction;

		[SerializeField]
		private InputActionReference mouseMoveAction;

		[SerializeField]
		private InputActionReference moveAction;

		[SerializeField]
		private InputActionReference zoomAction;

		private const float FOCUS_RADIUS_FACTOR = 0.58f;

		private const float FOCUS_DISTANCE_FACTOR = 1.4f;

		private const float FOCUS_SPEED = 3f;

		private const float FOCUS_END_EPSILON = 0.001f;

		private const float MAX_DELTA_TIME = 0.1f;

		private const float BORDER = 1.5f;

		private const float ASPECT = 16f / 9f;

		private Camera camera;

		private GameState gameState;

		private float2 inputMove;

		private float2 inputBorderMove;

		private float2 inputMouseMove;

		private float inputZoom;

		private bool grabbed;

		public Focus? focus;

		// Rebuild: cached input callbacks.
		private Action<InputAction.CallbackContext> inputMoveCallback;

		private Action<InputAction.CallbackContext> inputZoomCallback;

		private Action<InputAction.CallbackContext> inputGrabCallback;

		private Action<InputAction.CallbackContext> inputMouseMoveCallback;

		public bool Grabbed => grabbed;

		// Built-in mods (LobbyRules big islands, visual only): a focus larger than this is flown to as if it had this radius, so a big island opens
		// at a normal island's distance (0 = no cap); the panning area and the lowest height are widened for the match and put back after it.
		public static float FocusRadiusCap;

		public float BaseHorizontalBound
		{
			get => baseHorizontalBound;
			set => baseHorizontalBound = value;
		}

		public float MinHeight
		{
			get => minHeight;
			set => minHeight = value;
		}

		// Island closest to where the camera would be if it focused that island (within focusDistanceThreshold).
		public Island FocusedIsland { get; private set; }

		private float ZoomSmoothing => MiscCommands.Cinematic ? 1f : zoomSmoothing;

		private float MouseMoveSmoothing => MiscCommands.Cinematic ? 1f : mouseMoveSmoothing;

		private float ClampedDeltaTime => math.clamp(Time.unscaledDeltaTime, 0f, MAX_DELTA_TIME);

		protected void Awake()
		{
			camera = viewport.GetComponentInChildren<Camera>();
			gameState = FindFirstObjectByType<GameState>();
			inputMoveCallback = InputMove;
			inputZoomCallback = InputZoom;
			inputGrabCallback = InputGrab;
			inputMouseMoveCallback = InputMouseMove;
		}

		protected void OnEnable()
		{
			grabAction.action.AddCallback(inputGrabCallback);
			mouseMoveAction.action.AddCallback(inputMouseMoveCallback);
			moveAction.action.AddCallback(inputMoveCallback);
			zoomAction.action.AddCallback(inputZoomCallback);
		}

		protected void OnDisable()
		{
			grabAction.action.RemoveCallback(inputGrabCallback);
			mouseMoveAction.action.RemoveCallback(inputMouseMoveCallback);
			moveAction.action.RemoveCallback(inputMoveCallback);
			zoomAction.action.RemoveCallback(inputZoomCallback);
		}

		protected void Update()
		{
			if (focus.HasValue && !MiscCommands.FreeCam)
			{
				UpdatePositionFocus(focus.Value);
			}
			else
			{
				UpdatePositionMove();
			}
			float altitude = transform.position.y;
			viewport.localRotation = Quaternion.AngleAxis(-(Pitch(altitude) * Mathf.Rad2Deg), Vector3.right);
			if (gameState == null)
			{
				return;
			}
			float best = FloatMath.Sq(focusDistanceThreshold);
			Island closest = null;
			float3 position = transform.position;
			foreach (Island island in gameState.islands)
			{
				float distance = math.distancesq(Position(new Focus(island.grid)), position);
				if (distance < best)
				{
					best = distance;
					closest = island;
				}
			}
			FocusedIsland = closest;
		}

		private void UpdatePositionMove()
		{
			UpdateBorderMove();
			float zoomStep = ClampedDeltaTime * ZoomSmoothing * inputZoom;
			inputZoom -= zoomStep;
			float2 mouseStep = ClampedDeltaTime * MouseMoveSmoothing * inputMouseMove;
			inputMouseMove -= mouseStep;
			float2 move = inputMove.Equals(float2.zero) ? inputBorderMove : inputMove;
			float3 position = transform.position;
			Mouse mouse = Mouse.current;
			Vector2 mousePosition = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
			float3 direction = camera.ScreenPointToRay(mousePosition).direction;
			// Ground point (y = 0) under the mouse before zooming.
			float3 ground = position + direction * (position.y / -direction.y);
			float3 zoom = direction * (ZoomSpeed(position.y) * zoomStep);
			if (zoom.y + position.y < minHeight)
			{
				zoom *= (minHeight - position.y) / zoom.y;
			}
			if (position.y + zoom.y > maxHeight)
			{
				zoom *= (maxHeight - position.y) / zoom.y;
			}
			float3 zoomed = position + zoom;
			// The viewport pitch changes with altitude: turn the mouse ray with it, then move so the same ground
			// point stays under the mouse.
			float pitchDelta = Pitch(zoomed.y) - Pitch(position.y);
			float3 right = transform.right;
			float3 turned = math.mul(quaternion.AxisAngle(right, -pitchDelta), direction);
			float3 newGround = zoomed + turned * (zoomed.y / -turned.y);
			float3 next = zoomed + (ground - newGround);
			float dt = ClampedDeltaTime;
			float3 moveDirection = transform.TransformDirection(new Vector3(move.x, 0f, move.y));
			next += moveDirection * (math.sqrt(next.y) * moveSpeed * dt);
			float3 mouseDirection = transform.TransformDirection(new Vector3(mouseStep.x, 0f, mouseStep.y));
			next += mouseDirection * (math.sqrt(next.y) * mouseMoveSpeed);
			next.y = math.clamp(next.y, minHeight, maxHeight);
			// Keep the view over the play area: the box shrinks as the camera rises.
			float3 up = transform.up;
			float3 forward = transform.forward;
			float bound = math.max(baseHorizontalBound - math.tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * next.y, 0f);
			float depthBound = bound / ASPECT;
			float3 clamped = up * math.dot(next, up)
				+ right * math.clamp(math.dot(next, right), -bound, bound)
				+ forward * math.clamp(math.dot(next, forward), -depthBound, depthBound);
			transform.position = clamped;
		}

		// Flies to the focus (input zeroed), snapping at the end; a focus with StopAfterEnd is then released.
		private void UpdatePositionFocus(Focus focus)
		{
			inputMove = float2.zero;
			inputBorderMove = float2.zero;
			inputMouseMove = float2.zero;
			inputZoom = 0f;
			float remaining = focus.EndTime - Time.unscaledTime;
			float3 target = Position(focus);
			if (remaining <= FOCUS_END_EPSILON)
			{
				transform.position = target;
				if (focus.StopAfterEnd)
				{
					this.focus = null;
				}
				return;
			}
			float3 position = transform.position;
			float t = math.clamp(Time.unscaledDeltaTime * 2f * FOCUS_SPEED / remaining, 0f, 1f);
			transform.position = position + t * (target - position);
		}

		// Screen border scrolling (1.5 px), only while the mouse-move action is enabled and the window has focus.
		private void UpdateBorderMove()
		{
			inputBorderMove = float2.zero;
			if (!Application.isFocused || !mouseMoveAction.action.enabled)
			{
				return;
			}
			Mouse mouse = Mouse.current;
			if (mouse == null)
			{
				return;
			}
			Vector2 position = mouse.position.ReadValue();
			if (position.x < BORDER)
			{
				inputBorderMove = new float2(-1f, 0f);
			}
			if (Screen.width - BORDER < position.x)
			{
				inputBorderMove = new float2(1f, 0f);
			}
			if (position.y < BORDER)
			{
				inputBorderMove = new float2(0f, -1f);
			}
			if (Screen.height - BORDER < position.y)
			{
				inputBorderMove = new float2(0f, 1f);
			}
		}

		// Viewport pitch in radians.
		private float Pitch(float altitude)
		{
			return pitchCurve.Evaluate(altitude) * Mathf.Deg2Rad;
		}

		private float ZoomSpeed(float altitude)
		{
			return altitude / 100f * zoomSpeed;
		}

		// Altitude at which a circle of this radius fills the vertical field of view.
		private float Altitude(float focusRadius)
		{
			return focusRadius / math.tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
		}

		private float3 Position(Focus focus)
		{
			float altitude = Altitude(FocusRadiusCap > 0f && focus.Radius > FocusRadiusCap ? FocusRadiusCap : focus.Radius);
			float3 position = focus.Position.X0Y();
			float angle = math.PI / 2f - Pitch(altitude);
			float distance = math.tan(angle) * altitude;
			float3 forward = transform.forward;
			return position + new float3(0f, altitude, 0f) + forward * (distance * FOCUS_DISTANCE_FACTOR);
		}

		private void InputMove(InputAction.CallbackContext context)
		{
			inputMove = context.ReadValue<Vector2>();
		}

		private void InputZoom(InputAction.CallbackContext context)
		{
			if (context.performed)
			{
				inputZoom += context.ReadValue<float>();
			}
		}

		private void InputGrab(InputAction.CallbackContext context)
		{
			grabbed = context.ReadValueAsButton();
		}

		private void InputMouseMove(InputAction.CallbackContext context)
		{
			if (context.performed && grabbed)
			{
				inputMouseMove -= (float2)context.ReadValue<Vector2>();
			}
		}
	}
}
