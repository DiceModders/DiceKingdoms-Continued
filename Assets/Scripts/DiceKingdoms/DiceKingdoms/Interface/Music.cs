using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Match music: the local civilization's theme, the combat theme 5 s into a combat playback (a decisive variant
	/// when someone is about to win), and a winning / losing theme at the end. Tracks cross-fade over transitionDuration.
	/// </summary>
	public class Music : MonoBehaviour
	{
		[SerializeField]
		[Header("Sounds")]
		private Sound europeTrack;

		[SerializeField]
		private Sound middleEastTrack;

		[SerializeField]
		private Sound vikingTrack;

		[SerializeField]
		private Sound ancientTrack;

		[SerializeField]
		private Sound mayaTrack;

		[SerializeField]
		private Sound combatTrack;

		[SerializeField]
		private Sound combatDecisiveTrack;

		[SerializeField]
		private Sound winningTrack;

		[SerializeField]
		private Sound loosingTrack;

		[SerializeField]
		[Header("Constants")]
		private float transitionDuration;

		// Combat music starts this long after the combat playback (phase SYNC) begins.
		private const float COMBAT_TRACK_DELAY = 5f;

		// Below this volume a fading source is stopped.
		private const float SILENT_VOLUME = 1e-4f;

		private AudioSources audioSources;

		private bool someoneWinning;

		private Sound currentTrack;

		private AudioSources.AllocatedSource currentSource;

		private readonly List<AudioSources.AllocatedSource> dyingSources = new List<AudioSources.AllocatedSource>();

		private GameState GameState { get; set; }

		private Sound CombatTrack
		{
			get
			{
				ITurnPhase phase = GameState.TurnPhase;
				if (phase is CombatPhase && phase.State == PhaseState.SYNC && phase.TimeSinceSync >= COMBAT_TRACK_DELAY)
				{
					return someoneWinning ? combatDecisiveTrack : combatTrack;
				}
				return null;
			}
		}

		private Sound WinTrack
		{
			get
			{
				if (GameState.TurnPhase is WinPhase winPhase && winPhase.StateWin.HasValue)
				{
					return Team.Same(winPhase.StateWin.Value.winner, Player.LocalPlayer) ? winningTrack : loosingTrack;
				}
				return null;
			}
		}

		private Sound DefaultTrack
		{
			get
			{
				// Built-in mods: a mod civilization (Japan) plays its look-alike's theme (Looks == Civilization for 0..4).
				Civilization? civilization = Player.LocalPlayer != null ? Player.LocalPlayer.Skins?.Looks : null;
				return civilization switch
				{
					Civilization.EUROPE => europeTrack,
					Civilization.MIDDLE_EAST => middleEastTrack,
					Civilization.VIKING => vikingTrack,
					Civilization.ANCIENT => ancientTrack,
					Civilization.MAYA => mayaTrack,
					_ => null
				};
			}
		}

		private Sound Track => WinTrack ?? CombatTrack ?? DefaultTrack;

		protected void Awake()
		{
			audioSources = AudioSources.instance;
			GameState = FindFirstObjectByType<GameState>();
			currentSource = AudioSources.AllocatedSource.noop;
		}

		protected void OnEnable()
		{
			GameState.onEnterPhase += OnEnterPhase;
		}

		protected void OnDisable()
		{
			GameState.onEnterPhase -= OnEnterPhase;
		}

		protected void Update()
		{
			UpdateTrack();
			UpdateVolumes();
		}

		// Decisive combat music when the win check already has a (non-draw) winner.
		private void OnEnterPhase()
		{
			WinPhase.WinState? win = GameState.winPhase.CheckWin();
			someoneWinning = win.HasValue && !win.Value.IsDraw;
		}

		// Current track fades in, replaced tracks fade out and are dropped once silent.
		private void UpdateVolumes()
		{
			UpdateVolume(currentSource, 1f);
			for (int i = 0; i < dyingSources.Count; i++)
			{
				UpdateVolume(dyingSources[i], -1f);
			}
			if (dyingSources.Count != 0)
			{
				dyingSources.RemoveAll(isSilent);
			}
		}

		private static readonly System.Predicate<AudioSources.AllocatedSource> isSilent = IsSilent;

		private static bool IsSilent(AudioSources.AllocatedSource source)
		{
			return !source.IsActive || source.Volume == 0f;
		}

		private void UpdateVolume(AudioSources.AllocatedSource source, float factor)
		{
			float volume = Mathf.Clamp(source.Volume + Time.deltaTime * factor / transitionDuration, 0f, 1f);
			source.Volume = volume;
			if (source.Volume < SILENT_VOLUME)
			{
				source.Volume = 0f;
				source.Stop();
			}
		}

		// A track that ended (or never started) counts as none, so it is started again.
		private void UpdateTrack()
		{
			if (!currentSource.IsActive)
			{
				currentTrack = null;
			}
			Sound track = Track;
			if (currentTrack != track)
			{
				Transition(track);
			}
		}

		private void Transition(Sound track)
		{
			if (currentSource.IsActive)
			{
				dyingSources.Add(currentSource);
			}
			currentTrack = null;
			currentSource = AudioSources.AllocatedSource.noop;
			if (track != null)
			{
				currentTrack = track;
				currentSource = audioSources.Play(track, null);
				currentSource.Volume = 0f;
			}
		}
	}
}
