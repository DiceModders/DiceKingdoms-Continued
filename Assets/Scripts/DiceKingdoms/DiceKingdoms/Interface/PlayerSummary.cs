using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Utility.Pooling;

namespace DiceKingdoms.Interface
{
	public class PlayerSummary : MonoBehaviour, IPointerClickHandler, IEventSystemHandler
	{
		[SerializeField]
		[Header("References")]
		private Image pennantImage;

		[SerializeField]
		private Ripple pennantRipple;

		[SerializeField]
		private Label playerNameLabel;

		[SerializeField]
		private Label attackPowerLabel;

		[SerializeField]
		private Label defensePowerLabel;

		[SerializeField]
		private Label populationLabel;

		[SerializeField]
		private Image connectionImage;

		[SerializeField]
		private Image awaitingImage;

		[SerializeField]
		private Transform combatPreview;

		[SerializeField]
		private Image attackerPrefab;

		[SerializeField]
		private Image ornamentImage;

		[SerializeField]
		private ResourceIcons resourceIcons;

		[SerializeField]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private PowerConstants powerConstants;

		[SerializeField]
		private Label disaters;

		[SerializeField]
		[Header("Sprites")]
		private Sprite hostSprite;

		[SerializeField]
		private Sprite disconnectedSprite;

		[SerializeField]
		private Sprite defeatedSprite;

		[SerializeField]
		private Sprite aiSprite;

		[SerializeField]
		private Sprite ornamentFocusedSprite;

		[SerializeField]
		private Sprite ornamentUnFocusedSprite;

		[SerializeField]
		[Header("Constants")]
		private float winFlickerPeriod;

		private GameState gameState;

		private Island island;

		private CombatGrid combatGrid;

		private CameraMovement cameraMovement;

		private List<Image> attackers = new List<Image>();

		private bool winning;

		private Sprite winningSprite;

		private StatefulText<int> attackPowerStateful;

		private StatefulText<int> defensePowerStateful;

		private StatefulText<int> populationStateful;

		private float nextPowerUpdate;

		// Scratch list for the distinct attackers of the combat preview (filled only when the preview opens).
		private readonly List<Player> attackerOwners = new List<Player>();

		public Island Island => island;

		protected void Awake()
		{
			gameState = FindObjectOfType<GameState>();
			cameraMovement = FindObjectOfType<CameraMovement>();
			attackPowerStateful = new StatefulText<int>(0, value => new StructuredText($"{value} {(ITextElement)ITextElement.OtherIcon.ATTACK_POWER}"));
			attackPowerStateful.Bind(attackPowerLabel);
			defensePowerStateful = new StatefulText<int>(0, value => new StructuredText($"{value} {(ITextElement)ITextElement.OtherIcon.SHIELD}"));
			defensePowerStateful.Bind(defensePowerLabel);
			populationStateful = new StatefulText<int>(0, value => new StructuredText($"{value} {(ITextElement)ITextElement.OtherIcon.POPULATION}"));
			populationStateful.Bind(populationLabel);
		}

		protected void OnEnable()
		{
			gameState.onEnterPhase += OnEnterPhase;
			gameState.onSyncPhase += OnSyncPhase;
			gameState.onDisasterLog += OnDisasterLog;
		}

		protected void OnDisable()
		{
			gameState.onEnterPhase -= OnEnterPhase;
			gameState.onSyncPhase -= OnSyncPhase;
			gameState.onDisasterLog -= OnDisasterLog;
		}

		protected void Update()
		{
			if (island == null)
			{
				return;
			}
			// StatefulText only re-renders when the value changes.
			// Rebuild: four times a second is enough; the original added everything up in every frame.
			if (Time.unscaledTime >= nextPowerUpdate)
			{
				nextPowerUpdate = Time.unscaledTime + 0.25f;
				attackPowerStateful.State = Mathf.RoundToInt(powerConstants.AttackPower(island));
				defensePowerStateful.State = Mathf.RoundToInt(powerConstants.DefensePower(island));
			}
			populationStateful.State = island.grid.Population;

			Player owner = island.Owner;
			if (owner.IsDefeated)
			{
				if (pennantImage.overrideSprite != defeatedSprite)
				{
					pennantImage.sprite = defeatedSprite;
					pennantRipple.Emit();
				}
			}
			else if (winning && ((int)(Time.time / winFlickerPeriod) & 1) == 0)
			{
				if (pennantImage.overrideSprite != winningSprite)
				{
					pennantImage.sprite = winningSprite;
				}
			}
			else
			{
				pennantImage.sprite = owner.Color.PennantSprite;
			}

			Sprite connection;
			if (owner.IsAI)
			{
				connection = aiSprite;
			}
			else if (!owner.IsConnected)
			{
				connection = disconnectedSprite;
			}
			else
			{
				connection = owner.IsOwnedByServer ? hostSprite : null;
			}
			connectionImage.sprite = connection;
			connectionImage.enabled = connectionImage.overrideSprite != null;
			awaitingImage.enabled = owner.IsAwaited;

			UpdateCombatPreview();

			if (cameraMovement != null)
			{
				ornamentImage.sprite = island == cameraMovement.FocusedIsland ? ornamentFocusedSprite : ornamentUnFocusedSprite;
			}
		}

		// The preview shows one pennant per attacker while the combat phase of this island is syncing and not ended.
		private void UpdateCombatPreview()
		{
			bool show = false;
			ITurnPhase turnPhase = island.GameState.TurnPhase;
			if (turnPhase == island.GameState.combatPhase && turnPhase.State == PhaseState.SYNC)
			{
				if (combatGrid == null)
				{
					// Rebuild: the island's combat data knows its fight. The original searched the whole island (thousands of
					// objects) every frame, for every island that nobody attacks.
					combatGrid = island.GameState.combatPhase.Data(island).CombatGrid;
				}
				// Built-in mods (Tweaks anonymous attacks): no attacker flags.
				show = combatGrid != null && !combatGrid.Ended && !DiceKingdoms.Mods.TweaksFeature.AnonymousActive;
			}
			else
			{
				combatGrid = null;
			}

			GameObject preview = combatPreview.gameObject;
			if (preview.activeSelf == show)
			{
				return;
			}
			preview.SetActive(show);
			if (!show)
			{
				for (int i = 0; i < attackers.Count; i++)
				{
					Pooling.Free(attackers[i]);
				}
				attackers.Clear();
				return;
			}
			IReadOnlyCollection<Deployment> deployments = combatGrid.Deployments;
			if (deployments == null)
			{
				return;
			}
			Player defender = island.Owner;
			attackerOwners.Clear();
			foreach (Deployment deployment in deployments)
			{
				Player attacker = deployment.Owner;
				if (attackerOwners.Contains(attacker))
				{
					continue;
				}
				attackerOwners.Add(attacker);
				if (attacker != defender)
				{
					Image image = Pooling.Allocate(attackerPrefab, combatPreview);
					image.sprite = attacker.Color.PennantSprite;
					attackers.Add(image);
				}
			}
			attackerOwners.Clear();
		}

		public void SetIsland(Island island)
		{
			this.island = island;
			Player owner = island.Owner;
			pennantImage.sprite = owner.Color.PennantSprite;
			playerNameLabel.Color = owner.Color.Color;
			playerNameLabel.SetText(new StructuredText($"{owner}"));
		}

		public void Clear()
		{
			disaters.SetText(StructuredText.EMPTY);
		}

		// Flies the camera to the island unless a focus that stays is already running.
		public void OnPointerClick(PointerEventData eventData)
		{
			if (island == null)
			{
				return;
			}
			CameraMovement.Focus? focus = cameraMovement.focus;
			if (!focus.HasValue || focus.Value.StopAfterEnd)
			{
				cameraMovement.focus = new CameraMovement.Focus(island.grid);
			}
		}

		private void OnEnterPhase()
		{
			if (island == null)
			{
				return;
			}
			WinPhase.WinState? winState = gameState.winPhase.CheckWin();
			winning = winState.HasValue && winState.Value.winner == island.Owner;
			if (winning)
			{
				WinPhase.WinState state = winState.Value;
				switch (state.reason)
				{
					case WinPhase.WinState.Reason.MILITARY:
						winningSprite = resourceIcons[Resource.MILITARY];
						break;
					case WinPhase.WinState.Reason.WONDER:
						winningSprite = state.winner.Skins.GetBuildingVisualPrefab(buildingTypes.wonder).Icon(state.winner.Color);
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}
			// A new turn (harvest entered) clears the disaster line.
			if (gameState.harvestPhase.State != PhaseState.INACTIVE)
			{
				disaters.SetText(StructuredText.EMPTY);
			}
		}

		private void OnSyncPhase()
		{
			if (gameState.combatPhase.State == PhaseState.INACTIVE)
			{
				return;
			}
			disaters.SetText(StructuredText.EMPTY);
		}

		private void OnDisasterLog(Player player, StructuredText text)
		{
			if (island != null && player != island.Owner)
			{
				return;
			}
			disaters.SetText(disaters.Text + $"{text} ");
		}
	}
}
