using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Interface
{
	// Phase clock: turn number, seconds left (ACTIVE: phase time, SYNC: sync time), a hand turning to the phase's
	// quarter, tick sounds for the last seconds, a reminder sound when only the local player is awaited, and the
	// phase icons after the banner.
	public class Timer : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Label turnLabel;

		[SerializeField]
		private Label timeLabel;

		[SerializeField]
		private Ripple tickRipple;

		[SerializeField]
		private RectTransform[] rotating;

		[SerializeField]
		private GameObject iconsHarvest;

		[SerializeField]
		private GameObject iconsDisasters;

		[SerializeField]
		private GameObject iconsBuild;

		[SerializeField]
		private GameObject iconsCombat;

		[SerializeField]
		[Header("Sounds")]
		private Sound awaitedSound;

		[SerializeField]
		private Sound tickSound;

		[Header("Constants")]
		[SerializeField]
		private float clockDamper;

		[SerializeField]
		private float clockSpring;

		[SerializeField]
		private float iconsDelay;

		[SerializeField]
		private int tickSoundCount;

		[SerializeField]
		private float awaitedSoundDelay;

		private const float MAX_DELTA_TIME = 0.05f;

		private float clockRotation;

		private float clockRotationSpeed;

		private StatefulText<Opt<int>> turnStateful;

		private StatefulText<Opt<int>> timeStateful;

		private Interface @interface;

		private int? previousTickPotentialSound;

		private float? awaitedSince;

		// Rebuild: icon visibility is pushed only when it changes (0 = none, 1..4 = harvest..combat, -1 = unset).
		private int shownIcons = -1;

		// Only the local player is still awaited (and there is another human).
		private bool Awaited
		{
			get
			{
				ITurnPhase phase = @interface.GameState.TurnPhase;
				if (phase.State != PhaseState.ACTIVE)
				{
					return false;
				}
				Player local = Player.LocalPlayer;
				if (!local.IsAwaited)
				{
					return false;
				}
				List<Player> players = @interface.GameState.Players;
				for (int i = 0; i < players.Count; i++)
				{
					Player player = players[i];
					if (player != local && player.IsAwaited)
					{
						return false;
					}
				}
				return !IsSolo;
			}
		}

		private bool IsSolo
		{
			get
			{
				List<Player> players = @interface.GameState.Players;
				for (int i = 0; i < players.Count; i++)
				{
					Player player = players[i];
					if (player != Player.LocalPlayer && !player.IsAI)
					{
						return false;
					}
				}
				return true;
			}
		}

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			turnStateful = new StatefulText<Opt<int>>(default, RenderTurn);
			turnStateful.Bind(turnLabel);
			timeStateful = new StatefulText<Opt<int>>(default, RenderTime);
			timeStateful.Bind(timeLabel);
		}

		private static StructuredText RenderTurn(Opt<int> turn)
		{
			if (!turn.hasValue)
			{
				return StructuredText.EMPTY;
			}
			ITextElement element = ITextElement.L("timer.turn", new ITextElement.Integer { value = turn.value });
			return new StructuredText($"{element}");
		}

		private static StructuredText RenderTime(Opt<int> time)
		{
			if (!time.hasValue)
			{
				return StructuredText.EMPTY;
			}
			return new StructuredText($"{time.value}");
		}

		private static Opt<int> Some(int value)
		{
			return new Opt<int> { hasValue = true, value = value };
		}

		private float Angle(ITurnPhase phase)
		{
			switch (phase)
			{
				case StartPhase _:
				case HarvestPhase _:
					return 0f;
				case DisastersPhase _:
					return 90f;
				case BuildPhase _:
					return 180f;
				case CombatPhase _:
					return 270f;
				case WinPhase _:
					return 0f;
				default:
					throw new ArgumentOutOfRangeException(nameof(phase), phase, null);
			}
		}

		// Whole seconds left (ceil), none when unlimited or over.
		private Opt<int> StateRemaining(float timeRemaining)
		{
			if (timeRemaining == float.PositiveInfinity || timeRemaining <= 0f)
			{
				return default;
			}
			return Some((int)Mathf.Max((float)Math.Ceiling(timeRemaining), 0f));
		}

		protected void Update()
		{
			GameState gameState = @interface.GameState;
			ITurnPhase phase = gameState.TurnPhase;
			if (phase == null)
			{
				turnStateful.State = default;
				timeStateful.State = default;
				SetIcons(0);
				return;
			}
			turnStateful.State = Some(gameState.TurnCounter);
			switch (phase.State)
			{
				case PhaseState.ACTIVE:
					timeStateful.State = StateRemaining(phase.TimeRemaining);
					break;
				case PhaseState.SYNC:
					timeStateful.State = StateRemaining(phase.TimeRemainingSync);
					break;
				default:
					timeStateful.State = default;
					break;
			}
			UpdateClockRotation(Angle(phase));
			UpdateTickSound();
			UpdateTimerAwaitedSound();
			if (phase.TimeSinceEnter < phase.BannerDuration + iconsDelay)
			{
				return;
			}
			int icons = phase switch
			{
				HarvestPhase _ => 1,
				DisastersPhase _ => 2,
				BuildPhase _ => 3,
				CombatPhase _ => 4,
				_ => 0
			};
			SetIcons(icons);
		}

		private void SetIcons(int icons)
		{
			if (shownIcons == icons)
			{
				return;
			}
			shownIcons = icons;
			iconsHarvest.SetActive(icons == 1);
			iconsDisasters.SetActive(icons == 2);
			iconsBuild.SetActive(icons == 3);
			iconsCombat.SetActive(icons == 4);
		}

		// Critically damped-ish spring towards the target quarter, always the short way round.
		private void UpdateClockRotation(float targetAngle)
		{
			float target = Mathf.Repeat(targetAngle, 360f);
			float delta = Mathf.Repeat(target - clockRotation + 180f, 360f);
			float dt = Mathf.Max(0f, Mathf.Min(MAX_DELTA_TIME, Time.deltaTime));
			clockRotationSpeed += dt * clockSpring * (delta - 180f) - dt * clockDamper * clockRotationSpeed;
			float rotation = Mathf.Repeat(clockRotationSpeed * dt + clockRotation, 360f);
			if (rotation == clockRotation)
			{
				return;
			}
			clockRotation = rotation;
			Quaternion localRotation = Quaternion.AngleAxis(clockRotation, Vector3.back);
			for (int i = 0; i < rotating.Length; i++)
			{
				rotating[i].localRotation = localRotation;
			}
		}

		// One tick each time the remaining whole seconds change while at most tickSoundCount are left.
		private void UpdateTickSound()
		{
			ITurnPhase phase = @interface.GameState.TurnPhase;
			Opt<int> remaining = phase.State == PhaseState.ACTIVE ? StateRemaining(phase.TimeRemaining) : default;
			int? current = remaining;
			if (current == previousTickPotentialSound)
			{
				return;
			}
			if (previousTickPotentialSound.HasValue && previousTickPotentialSound.Value <= tickSoundCount)
			{
				AudioSources.instance.Play(tickSound, null);
				tickRipple.Emit();
			}
			previousTickPotentialSound = current;
		}

		private void UpdateTimerAwaitedSound()
		{
			if (!Awaited)
			{
				awaitedSince = null;
				return;
			}
			if (!awaitedSince.HasValue)
			{
				awaitedSince = 0f;
				return;
			}
			float since = awaitedSince.Value;
			float deltaTime = Time.deltaTime;
			if (since < awaitedSoundDelay && awaitedSoundDelay <= since + deltaTime)
			{
				AudioSources.instance.Play(awaitedSound, null);
			}
			awaitedSince = since + deltaTime;
		}
	}
}
