using System;
using System.Runtime.CompilerServices;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// End screen: camera to the winner's island (the local one on a draw), victory sound, title (draw text, the
	// winning team in team games, else the winner) and icon (draw: disaster icon, military win: military icon,
	// wonder win: the winner's Wonder in their color). Continue hides it (spectator view), Main Menu leaves the game.
	public class WinInterface : PhaseInterface<WinData, WinIslandState>
	{
		private const string DISCORD_URL = "https://discord.gg/HPNj4htdKd";

		private const string STEAM_URL = "https://store.steampowered.com/app/1501690?utm_source=victory-screen";

		[Header("Sounds")]
		[SerializeField]
		private Sound victoryHitSound;

		[Header("References")]
		[SerializeField]
		private ResourceIcons resourceIcons;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private CameraMovement cameraMovement;

		[SerializeField]
		private Transform victoryVisual;

		[SerializeField]
		private Label victoryPlayerName;

		[SerializeField]
		private Image victoryImage;

		[SerializeField]
		private BaseButton victoryContinueButton;

		[SerializeField]
		private BaseButton victoryExitButton;

		[SerializeField]
		private BaseButton discordButton;

		[SerializeField]
		private BaseButton steamButton;

		[SerializeField]
		private Label gainGoldLabel;

		private AudioSources audioSources;

		[CompilerGenerated]
		private Action<WinPhase.WinState> m_OnPlayAnimation;

		// "+N" with the gold icon, or empty.
		public int? GoldGained
		{
			set
			{
				gainGoldLabel.SetText(value.HasValue
					? new StructuredText(FormattableStringFactory.Create("+{0}{1}", value.GetValueOrDefault(), Resource.GOLD))
					: StructuredText.EMPTY);
			}
		}

		public override bool AllowSkip => false;

		public event Action<WinPhase.WinState> OnPlayAnimation
		{
			[CompilerGenerated]
			add
			{
				m_OnPlayAnimation += value;
			}
			[CompilerGenerated]
			remove
			{
				m_OnPlayAnimation -= value;
			}
		}

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			victoryContinueButton.onClick += Continue;
			victoryExitButton.onClick += ExitGame;
			discordButton.onClick += OpenDiscord;
			steamButton.onClick += OpenSteam;
			GoldGained = null;
		}

		// Hides the end screen and frees the camera.
		private void Continue()
		{
			victoryVisual.gameObject.SetActive(false);
			cameraMovement.focus = null;
		}

		private static void ExitGame()
		{
			FindFirstObjectByType<GameState>().Exit();
		}

		private static void OpenDiscord()
		{
			Application.OpenURL(DISCORD_URL);
		}

		private static void OpenSteam()
		{
			Application.OpenURL(STEAM_URL);
		}

		public override void Sync()
		{
		}

		public override void Enter()
		{
			base.Enter();
			WinPhase.WinState? win = Data.StateWin;
			if (win.HasValue)
			{
				PlayAnimation(win.GetValueOrDefault());
			}
		}

		private void PlayAnimation(WinPhase.WinState winState)
		{
			m_OnPlayAnimation?.Invoke(winState);
			GameState gameState = GameState;
			Island island = gameState.Island(winState.IsDraw ? Player.LocalPlayer : winState.winner);
			cameraMovement.focus = new CameraMovement.Focus(island.grid, 0.5f, false);
			audioSources.Play(victoryHitSound, null);
			victoryVisual.gameObject.SetActive(true);
			FormattableString title;
			if (winState.IsDraw)
			{
				title = FormattableStringFactory.Create("Draw", Array.Empty<object>());
			}
			else if (gameState.LobbySettings.Teams)
			{
				title = FormattableStringFactory.Create("{0}", winState.winner.Team);
			}
			else
			{
				title = FormattableStringFactory.Create("{0}", winState.winner);
			}
			victoryPlayerName.SetText(new StructuredText(title));
			Sprite icon;
			if (winState.IsDraw)
			{
				icon = resourceIcons[Resource.DISASTER];
			}
			else
			{
				switch (winState.reason)
				{
					case WinPhase.WinState.Reason.MILITARY:
						icon = resourceIcons[Resource.MILITARY];
						break;
					case WinPhase.WinState.Reason.WONDER:
					{
						Player owner = island.Owner;
						icon = owner.Skins.GetBuildingVisualPrefab(buildingTypes.wonder).Icon(owner.Color);
						break;
					}
					default:
						throw new ArgumentOutOfRangeException();
				}
			}
			victoryImage.sprite = icon;
		}
	}
}
