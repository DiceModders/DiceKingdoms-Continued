using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// The island tile under the mouse (ground raycast) with the footprint cursor, its orientation/mirroring for
	// placing, and the colour style (neutral / valid / disease risk / invalid) from the colour palette.
	public class TilePointer : MonoBehaviour
	{
		public enum Style
		{
			NEUTRAL = 0,
			VALID = 1,
			RISK_DISEASE = 2,
			INVALID = 3
		}

		public struct Selection
		{
			public Island island;

			public int2 position;
		}

		[SerializeField]
		private Camera camera;

		[SerializeField]
		private CameraMovement cameraMovement;

		[SerializeField]
		private LayerMask groundLayer;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private int2 colorNeutral;

		[SerializeField]
		private int2 colorValid;

		[SerializeField]
		private int2 colorCanGetSick;

		[SerializeField]
		private int2 colorInvalid;

		[SerializeField]
		private TileCursor tileCursor;

		private GameState gameState;

		private Interface @interface;

		private readonly int2[] defaultTiles = { int2.zero };

		private Style currentStyle;

		private GridTransform gridTransform;

		public Selection? selection;

		// Rebuild: last cursor visibility pushed to the cursor object.
		private bool? cursorShown;

		// The ground plane for the mouse ray, a child of this object.
		private Transform groundCollider;

		public Style CurrentStyle
		{
			get => currentStyle;
			set
			{
				if (value != currentStyle)
				{
					currentStyle = value;
					tileCursor.Color = CurrentColor;
				}
			}
		}

		public Color CurrentColor
		{
			get
			{
				int2 position;
				switch (currentStyle)
				{
					case Style.NEUTRAL:
						position = colorNeutral;
						break;
					case Style.VALID:
						position = colorValid;
						break;
					case Style.RISK_DISEASE:
						position = colorCanGetSick;
						break;
					case Style.INVALID:
						position = colorInvalid;
						break;
					default:
						throw new System.ArgumentOutOfRangeException();
				}
				return colorPalette.Texture.GetPixel(position.x, position.y);
			}
		}

		public ColoredPaperUtils.TintColors PreviewTint => PreviewTintFromColor(CurrentColor);

		public GridTransform GridTransform => gridTransform;

		public GridTransform.Orientation Orientation
		{
			get => gridTransform.orientation;
			set => gridTransform.orientation = value;
		}

		public GridTransform.Mirroring Mirroring
		{
			get => gridTransform.mirroring;
			set => gridTransform.mirroring = value;
		}

		// Half-transparent tint with a faint glow of the same colour (building preview).
		public static ColoredPaperUtils.TintColors PreviewTintFromColor(Color color)
		{
			return new ColoredPaperUtils.TintColors
			{
				color = new Color(color.r, color.g, color.b, 0.5f),
				emission = new Color(color.r, color.g, color.b, 0.1f)
			};
		}

		// Back to the neutral one-tile cursor, east and not mirrored (same body as Start in the original).
		public void Reset()
		{
			CurrentStyle = Style.NEUTRAL;
			tileCursor.SetTiles(defaultTiles);
			gridTransform.orientation = GridTransform.Orientation.EAST;
			gridTransform.mirroring = GridTransform.Mirroring.STANDARD;
		}

		protected void Awake()
		{
			gameState = FindFirstObjectByType<GameState>();
			@interface = GetComponentInParent<Interface>();
			groundCollider = GetComponentInChildren<BoxCollider>(true).transform;
		}

		protected void Start()
		{
			Reset();
		}

		protected void Update()
		{
			Mouse mouse = Mouse.current;
			if (mouse == null)
			{
				return;
			}
			UpdateSelection(mouse.position.ReadValue());
			bool shown = selection.HasValue;
			if (cursorShown != shown)
			{
				cursorShown = shown;
				tileCursor.gameObject.SetActive(shown);
			}
			if (shown)
			{
				gridTransform.Apply(transform, selection.Value.island.grid.transform);
				// A mirrored footprint flips this object; flipped again the plane stays unmirrored (a box collider cannot be negative).
				groundCollider.localScale = transform.localScale;
			}
		}

		public void SetTiles(int2[] localPositions)
		{
			tileCursor.SetTiles(localPositions);
		}

		// Tile of the last island (in island order) whose grid square contains the ground hit, sampled half a tile
		// below the surface. No selection over UI, unfocused, while grabbing the camera or with the HUD hidden.
		private void UpdateSelection(Vector3 mousePosition)
		{
			EventSystem eventSystem = EventSystem.current;
			if (eventSystem == null || eventSystem.IsPointerOverGameObject() || !Application.isFocused
				|| cameraMovement.Grabbed || @interface.Hidden)
			{
				selection = null;
				return;
			}
			Ray ray = camera.ScreenPointToRay(mousePosition);
			if (!Physics.Raycast(ray, out RaycastHit hit, float.PositiveInfinity, groundLayer))
			{
				selection = null;
				return;
			}
			Vector3 point = hit.point;
			Island found = null;
			foreach (Island island in gameState.islands)
			{
				IslandGrid grid = island.grid;
				float3 center = grid.Center;
				float2 distance = math.abs(center.xz - new float2(point.x, point.z));
				if (distance.x <= grid.size.x * 0.5f && distance.y <= grid.size.y * 0.5f)
				{
					found = island;
				}
			}
			if (found == null)
			{
				selection = null;
				return;
			}
			Vector3 local = found.grid.transform.InverseTransformPoint(point - hit.normal * 0.5f);
			int2 tile = (int2)math.floor(new float2(local.x, local.z));
			selection = new Selection { island = found, position = tile };
			gridTransform.position = tile;
		}
	}
}
