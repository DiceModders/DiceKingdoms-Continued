using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Meta;
using MLAPI;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// One lobby slot (its sibling index is the slot). Empty: "add AI" / "join" buttons. Taken: name or AI difficulty,
	/// pennant, castle icon, color / civilization / kick / ready controls. StartGame assigns <see cref="player"/>.
	/// </summary>
	public class StartGamePlayerEntry : MonoBehaviour
	{
		[HideInInspector]
		public Player player;

		[Header("References")]
		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private Label usernameLabel;

		[SerializeField]
		private Image pennantImage;

		[SerializeField]
		private Image castleImage;

		[SerializeField]
		private BaseButton nextColorButton;

		[SerializeField]
		private BaseButton nextCivilizationButton;

		[SerializeField]
		private BaseButton kickButton;

		[SerializeField]
		private BaseButton aiButton;

		[SerializeField]
		private BaseButton joinButton;

		[SerializeField]
		private Toggle readyToggle;

		[SerializeField]
		private GameObject hostIcon;

		[SerializeField]
		private Dropdown aiDifficultyDropdown;

		[SerializeField]
		private FriendVisual friendVisual;

		[SerializeField]
		private GameObject emptyHolder;

		[SerializeField]
		private GameObject playerHolder;

		private GameState gameState;

		private StartGame startGame;

		/// <summary>Rebuild: the host icon's sprite (the built-in Tweaks "next host" button uses it).</summary>
		public Sprite HostIconSprite => hostIcon != null && hostIcon.TryGetComponent(out Image image) ? image.sprite : null;

		// Rebuild caches: the original rebuilt the label and the difficulty entries every frame.
		private Player labelPlayer;

		private string labelName;

		private PlayerColor labelColor;

		private Player dropdownPlayer;

		private PlayerColor dropdownColor;

		private static readonly Player.AIState.DifficultyLevel[] DIFFICULTY_LEVELS = ListedDifficultyLevels();

		protected void Awake()
		{
			gameState = FindFirstObjectByType<GameState>();
			startGame = GetComponentInParent<StartGame>();
			nextColorButton.onClick += OnNextColor;
			nextCivilizationButton.onClick += OnNextCivilization;
			aiDifficultyDropdown.onSelect += OnSelectDifficulty;
			kickButton.onClick += OnKick;
			readyToggle.onChange += OnReadyChange;
			aiButton.onClick += OnAddAI;
			joinButton.onClick += OnJoin;
		}

		private void OnNextColor()
		{
			player.NextColor();
		}

		private void OnNextCivilization()
		{
			player.NextCivilization();
		}

		// Only the owner (the host for AI players) changes the difficulty; the strategy is kept.
		private void OnSelectDifficulty(object level)
		{
			if (player == null || !player.IsOwner)
			{
				return;
			}
			Player.AIState? ai = player.AI;
			if (!ai.HasValue)
			{
				return;
			}
			Player.AIState.DifficultyLevel difficulty = (Player.AIState.DifficultyLevel)level;
			if (difficulty == ai.Value.Difficulty)
			{
				return; // Rebuild: skip the no-op write (e.g. when Update syncs the dropdown to the synced value).
			}
			player.AI = new Player.AIState(difficulty, ai.Value.Strategy);
		}

		private void OnKick()
		{
			if (player.IsAI)
			{
				gameState.RemovePlayer(player);
			}
			else
			{
				NetworkingManager.Singleton.DisconnectClient(player.InitialOwnerId);
			}
		}

		private void OnReadyChange(bool value)
		{
			if (player.IsOwner)
			{
				player.StartGameReady = value;
			}
		}

		private void OnAddAI()
		{
			gameState.AddAI(null, transform.GetSiblingIndex());
		}

		private void OnJoin()
		{
			Player.LocalPlayer.JoinStartGameSlot(transform.GetSiblingIndex());
		}

		private static Player.AIState.DifficultyLevel[] ListedDifficultyLevels()
		{
			Array values = Enum.GetValues(typeof(Player.AIState.DifficultyLevel));
			List<Player.AIState.DifficultyLevel> listed = new List<Player.AIState.DifficultyLevel>(values.Length);
			foreach (Player.AIState.DifficultyLevel level in values)
			{
				if (level != Player.AIState.DifficultyLevel.PASSIVE)
				{
					listed.Add(level);
				}
			}
			return listed.ToArray();
		}

		// The unit shown next to each difficulty name.
		private static Unit.Type DifficultyLevelUnitType(Player.AIState.DifficultyLevel difficultyLevel)
		{
			return difficultyLevel switch
			{
				Player.AIState.DifficultyLevel.PASSIVE => Unit.Type.PEASANT,
				Player.AIState.DifficultyLevel.PEASANT => Unit.Type.PEASANT,
				Player.AIState.DifficultyLevel.BOURGEOIS => Unit.Type.BOURGEOIS,
				Player.AIState.DifficultyLevel.GENERAL => Unit.Type.GENERAL,
				Player.AIState.DifficultyLevel.KING => Unit.Type.KING,
				Player.AIState.DifficultyLevel.SORCERER => Unit.Type.SORCERER,
				_ => throw new ArgumentOutOfRangeException(nameof(difficultyLevel), difficultyLevel, null)
			};
		}

		// Entries: "<unit icon in the player's color> <ai.difficulty.LEVEL>", value = the level.
		// Rebuilt only when the slot's player or its color changes (the original did it every frame).
		private void UpdateDifficultyDropdown()
		{
			PlayerColor color = player.Color;
			if (dropdownPlayer == player && dropdownColor == color)
			{
				return;
			}
			dropdownPlayer = player;
			dropdownColor = color;
			List<(StructuredText label, object value)> entries = new List<(StructuredText, object)>(DIFFICULTY_LEVELS.Length);
			foreach (Player.AIState.DifficultyLevel level in DIFFICULTY_LEVELS)
			{
				(Unit.Type, Player) unit = (DifficultyLevelUnitType(level), player);
				ITextElement.Localized name = ITextElement.L(string.Format("ai.difficulty.{0}", level));
				entries.Add((new StructuredText((FormattableString)$"{unit} {name}"), level));
			}
			aiDifficultyDropdown.SetEntries(entries);
		}

		private void UpdateLabel()
		{
			string userName = player.UserName;
			PlayerColor color = player.Color;
			if (labelPlayer == player && labelName == userName && labelColor == color)
			{
				return;
			}
			labelPlayer = player;
			labelName = userName;
			labelColor = color;
			usernameLabel.SetText(new StructuredText((FormattableString)$"{player}"));
		}

		protected void Update()
		{
			bool isHost = gameState.IsOwner;
			bool matchmaking = startGame.isMatchmaking;
			if (player == null)
			{
				emptyHolder.SetActive(true);
				playerHolder.SetActive(false);
				aiButton.Interactable = !matchmaking && isHost;
				return;
			}
			emptyHolder.SetActive(false);
			playerHolder.SetActive(true);

			bool isAI = player.IsAI;
			if (isAI)
			{
				friendVisual.AiName = player.UserName;
				UpdateDifficultyDropdown();
			}
			else
			{
				friendVisual.FriendId = player.InitialOwnerId;
			}

			usernameLabel.gameObject.SetActive(!isAI);
			UpdateLabel();
			aiDifficultyDropdown.gameObject.SetActive(isAI);
			aiDifficultyDropdown.Interactable = player.IsOwner;

			// Ready toggle: lobby (not matchmaking) humans other than the host.
			bool isHostPlayer = !isAI && player.InitialOwnerId == gameState.OwnerClientId;
			if (!matchmaking && !isAI && !isHostPlayer)
			{
				readyToggle.gameObject.SetActive(true);
				readyToggle.Interactable = player.IsOwner;
				bool ready = player.StartGameReady;
				if (readyToggle.Value != ready)
				{
					readyToggle.Value = ready;
				}
			}
			else
			{
				readyToggle.gameObject.SetActive(false);
			}

			hostIcon.SetActive(isHostPlayer);
			PlayerColor color = player.Color;
			pennantImage.sprite = color.PennantSprite;
			castleImage.sprite = player.Skins.GetBuildingVisualPrefab(buildingTypes.castle).Icon(color);
			nextColorButton.Interactable = player.IsOwner && !gameState.LobbySettings.Teams;
			nextCivilizationButton.Interactable = player.IsOwner;

			Player.AIState? ai = player.AI;
			if (ai.HasValue && !Equals(aiDifficultyDropdown.SelectedValue, ai.Value.Difficulty))
			{
				aiDifficultyDropdown.SelectedValue = ai.Value.Difficulty;
			}

			kickButton.gameObject.SetActive(!matchmaking && isHost && player != Player.LocalPlayer);
		}
	}
}
