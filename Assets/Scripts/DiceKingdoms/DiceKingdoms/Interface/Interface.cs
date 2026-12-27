using System;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// In-match HUD root: shows the lobby panel until the local island exists, reveals the match HUD and the camera
	/// when the game starts, F3 hides the HUD, and keeps the cursor confined (locked while the camera is grabbed).
	/// </summary>
	public class Interface : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private GameObject[] requireStartGame;

		[SerializeField]
		private CameraMovement cameraMovement;

		[SerializeField]
		private GameObject[] hideInterface;

		[SerializeField]
		private StartGame startGame;

		public static readonly int2 CANVAS_SIZE = new int2(1920, 1080);

		// Camera glide to the local island when the match starts (seconds).
		private const float START_FOCUS_DURATION = 3f;

		private DisasterGauge disasterGauge;

		// Rebuild: last applied cursor / lobby-panel state (the original re-applied them every frame).
		private bool? cursorLocked;

		private Action<BuildingType> m_OnBuild;

		private Action<Technology> m_OnLearn;

		private Action m_OnPillage;

		private Action<(int needed, int consumed, int missing)> m_OnStarvation;

		public GameState GameState { get; private set; }

		public Island Island { get; set; }

		public Player Owner => Island.Owner;

		public bool Hidden { get; private set; }

		public event Action<BuildingType> OnBuild
		{
			add => m_OnBuild += value;
			remove => m_OnBuild -= value;
		}

		public event Action<Technology> OnLearn
		{
			add => m_OnLearn += value;
			remove => m_OnLearn -= value;
		}

		public event Action OnPillage
		{
			add => m_OnPillage += value;
			remove => m_OnPillage -= value;
		}

		public event Action<(int needed, int consumed, int missing)> OnStarvation
		{
			add => m_OnStarvation += value;
			remove => m_OnStarvation -= value;
		}

		protected void Awake()
		{
			GameState = FindFirstObjectByType<GameState>();
			cameraMovement.enabled = false;
			Hidden = false;
		}

		protected void Start()
		{
			disasterGauge = GetComponentInChildren<DisasterGauge>(true);
			GameState.onStartGame += OnGameStart;
			GameState.onReset += OnGameReset;
			GameState.onRejoin += OnGameRejoin;
		}

		protected void OnDestroy()
		{
			if (GameState != null)
			{
				GameState.onStartGame -= OnGameStart;
				GameState.onReset -= OnGameReset;
				GameState.onRejoin -= OnGameRejoin;
			}
		}

		private void OnGameStart()
		{
			SetActive(requireStartGame, true);
			cameraMovement.enabled = true;
			foreach (Island island in GameState.islands)
			{
				if (island.Owner.IsInitialOwner)
				{
					cameraMovement.focus = new CameraMovement.Focus(island.grid, START_FOCUS_DURATION);
				}
			}
			IPhaseInterface[] phaseInterfaces = GetComponentsInChildren<IPhaseInterface>();
			for (int i = 0; i < phaseInterfaces.Length; i++)
			{
				phaseInterfaces[i].OnDataInit();
			}
		}

		private void OnGameReset()
		{
			SetActive(requireStartGame, false);
		}

		// A rejoining player gets the disaster gauge of its island back.
		private void OnGameRejoin()
		{
			disasterGauge.Value = Island.statistics.Storage.stored.disaster;
		}

		private static void SetActive(GameObject[] objects, bool active)
		{
			for (int i = 0; i < objects.Length; i++)
			{
				objects[i].SetActive(active);
			}
		}

		protected void Update()
		{
			Keyboard keyboard = Keyboard.current;
			// F3 = screenshot mode (HUD and cursor hidden), as in the original. Ctrl+F3 is left to the perf overlay
			// (the original toggled both at once).
			if (keyboard != null && keyboard.f3Key.wasPressedThisFrame && !keyboard.ctrlKey.isPressed)
			{
				Hidden = !Hidden;
				SetActive(hideInterface, !Hidden);
			}
			UpdateCursor(Hidden || cameraMovement.Grabbed);
			UpdateStartGame();
		}

		// Locked and hidden while the HUD is hidden or the camera is grabbed, otherwise visible and confined to the window.
		private void UpdateCursor(bool @lock)
		{
			if (cursorLocked == @lock)
			{
				return;
			}
			cursorLocked = @lock;
			Cursor.visible = !@lock;
			Cursor.lockState = @lock ? CursorLockMode.Locked : CursorLockMode.Confined;
		}

		// The lobby panel is shown while the local player has no island yet (the original also hid it in Training).
		private void UpdateStartGame()
		{
			bool show = Player.LocalPlayer != null && Island == null;
			if (startGame != null && startGame.gameObject.activeSelf != show)
			{
				startGame.gameObject.SetActive(show);
			}
		}

		public void OnOnBuild(BuildingType type)
		{
			m_OnBuild?.Invoke(type);
		}

		public void OnOnLearn(Technology technology)
		{
			m_OnLearn?.Invoke(technology);
		}

		public void OnOnPillage()
		{
			m_OnPillage?.Invoke();
		}

		public void OnOnStarvation((int needed, int consumed, int missing) starvation)
		{
			m_OnStarvation?.Invoke(starvation);
		}
	}
}
