using CommandTerminal;
using DiceKingdoms.Game;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceKingdoms.Meta
{
	public class Cheats : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Technologies technologies;

		[SerializeField]
		private Disasters disasters;

		private static Cheats instance;

		private GameState gameState;

		private int defLimit;

		private bool enabledDisasters;

		private Disaster forcedDisaster;

		private bool rich;

		private float speedFactor;

		private float networkTimeReference;

		private float scaledNetworkTimeReference;

		// Cheats only work in a match with fewer than two human players.
		private bool Available
		{
			get
			{
				if (gameState == null)
				{
					return false;
				}
				int humans = 0;
				var players = gameState.Players;
				for (int i = 0; i < players.Count; i++)
				{
					if (!players[i].IsAI)
					{
						humans++;
					}
				}
				return humans < 2;
			}
		}

		protected void Awake()
		{
			if (instance != null)
			{
				DestroyImmediate(gameObject);
				return;
			}
			instance = this;
			SceneManager.sceneLoaded += OnSceneLoaded;
			Reload();
			Reset();
		}

		protected void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			if (instance == this)
			{
				instance = null;
			}
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			Reload();
		}

		private void Reload()
		{
			gameState = FindFirstObjectByType<GameState>();
			if (!Available)
			{
				Reset();
			}
		}

		private void Reset()
		{
			defLimit = 999;
			scaledNetworkTimeReference = 0f;
			enabledDisasters = true;
			rich = false;
			speedFactor = 1f;
			networkTimeReference = 0f;
		}

		protected void Update()
		{
			if (Available)
			{
				UpdateDisasters();
				UpdateRich();
			}
		}

		// Console commands: the [RegisterCommand] method declares name, argument count and help; the FrontCommand
		// method is what the console runs (availability check, argument parsing). Both only write this instance.
		private static bool CheckAvailable()
		{
			if (instance != null && instance.Available)
			{
				return true;
			}
			Terminal.Log(TerminalLogType.Error, "Cheats unavailable.");
			return false;
		}

		private void ResetDefLimit()
		{
			defLimit = 999;
		}

		private void UpdateDefLimit()
		{
		}

		private void DoDefLimit(int value)
		{
			defLimit = value;
		}

		[RegisterCommand(null, Help = "Limits the number of defenders.")]
		private static void CommandDefLimit(int value)
		{
			if (instance != null)
			{
				instance.DoDefLimit(value);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandDefLimit(CommandArg[] args)
		{
			if (!CheckAvailable())
			{
				return;
			}
			int value = args[0].Int;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoDefLimit(value);
			}
		}

		// instance.defLimit (999 unless the dev command lowered it). Rebuild: 999 without an instance.
		public static int DefLimit()
		{
			return instance != null ? instance.defLimit : 999;
		}

		private void ResetDisasters()
		{
			enabledDisasters = true;
		}

		// Disasters off: every island's disaster points are kept at 0.
		private void UpdateDisasters()
		{
			if (enabledDisasters)
			{
				return;
			}
			foreach (Island island in gameState.islands)
			{
				ResourceAmount stored = island.statistics.Storage.stored;
				stored[Resource.DISASTER] = 0;
				island.statistics.SetStored(stored);
			}
		}

		private void DoDisasters(bool active)
		{
			enabledDisasters = active;
		}

		[RegisterCommand(null, Help = "Enables disasters.")]
		private static void CommandDisasters(bool active)
		{
			if (instance != null)
			{
				instance.DoDisasters(active);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandDisasters(CommandArg[] args)
		{
			if (!CheckAvailable())
			{
				return;
			}
			bool active = args[0].Bool;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoDisasters(active);
			}
		}

		private void ResetForceDisaster()
		{
		}

		private void UpdateForceDisaster()
		{
		}

		// The disaster with this name, or none (unknown name clears the forced disaster).
		private void DoForceDisaster(string name)
		{
			forcedDisaster = null;
			Disaster[] values = disasters.Values;
			for (int i = 0; i < values.Length; i++)
			{
				if (values[i].name.Equals(name))
				{
					forcedDisaster = values[i];
					return;
				}
			}
		}

		// Help text as in the original (copied from deflimit there).
		[RegisterCommand(null, Help = "Limits the number of defenders.")]
		private static void CommandForceDisaster(string name)
		{
			if (instance != null)
			{
				instance.DoForceDisaster(name);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandForceDisaster(CommandArg[] args)
		{
			if (!CheckAvailable())
			{
				return;
			}
			string name = args[0].String;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoForceDisaster(name);
			}
		}

		// Read by DisastersPhase.RandomOccurrences. Rebuild: none without an instance (the original threw).
		[CanBeNull]
		public static Disaster ForcedDisaster()
		{
			return instance != null ? instance.forcedDisaster : null;
		}

		// Every technology, 16 passes so prerequisites are learnt first.
		private void DoLearnAll()
		{
			const int PASSES = 16;
			Technology[] values = technologies.Values;
			foreach (Island island in gameState.islands)
			{
				for (int pass = 0; pass < PASSES; pass++)
				{
					for (int i = 0; i < values.Length; i++)
					{
						island.statistics.LearnTechnology(values[i]);
					}
				}
			}
		}

		[RegisterCommand(null, Help = "Provides all research.")]
		private static void CommandLearnAll()
		{
			if (instance != null)
			{
				instance.DoLearnAll();
			}
		}

		[UsedImplicitly]
		private static void FrontCommandLearnAll(CommandArg[] args)
		{
			if (CheckAvailable() && !Terminal.IssuedError && instance != null)
			{
				instance.DoLearnAll();
			}
		}

		private void ResetLoadIsland()
		{
		}

		private void UpdateLoadIsland()
		{
		}

		// The local player's island takes the island code from the clipboard.
		private void DoLoadIsland()
		{
			Island island = gameState.islands.Find(IsLocalIsland);
			island.grid.LoadIslandFromClipboard();
		}

		private static bool IsLocalIsland(Island island)
		{
			return island.Owner == Player.LocalPlayer;
		}

		[RegisterCommand(null, Help = "Load island from clipboard.")]
		private static void CommandLoadIsland()
		{
			if (instance != null)
			{
				instance.DoLoadIsland();
			}
		}

		[UsedImplicitly]
		private static void FrontCommandLoadIsland(CommandArg[] args)
		{
			if (CheckAvailable() && !Terminal.IssuedError && instance != null)
			{
				instance.DoLoadIsland();
			}
		}

		// Returns the defenders limit field (as the original; nothing calls it).
		public static int LoadIsland()
		{
			return instance != null ? instance.defLimit : 999;
		}

		private void ResetRich()
		{
			rich = false;
		}

		// Rich: every island's storage is kept full (disaster points untouched).
		private void UpdateRich()
		{
			if (!rich)
			{
				return;
			}
			foreach (Island island in gameState.islands)
			{
				ResourceStorage storage = island.statistics.Storage;
				ResourceAmount full = storage.capacity;
				full[Resource.DISASTER] = storage.stored[Resource.DISASTER];
				island.statistics.SetStored(full);
			}
		}

		private void DoRich(bool active)
		{
			rich = active;
		}

		[RegisterCommand(null, Help = "Provides infinite resources.")]
		private static void CommandRich(bool active)
		{
			if (instance != null)
			{
				instance.DoRich(active);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandRich(CommandArg[] args)
		{
			if (!CheckAvailable())
			{
				return;
			}
			bool active = args[0].Bool;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoRich(active);
			}
		}

		// Phase clock: MLAPI network time, scaled by the speed cheat from the moment it was last changed.
		private float DoNetworkTime()
		{
			return (Raw() - networkTimeReference) * speedFactor + scaledNetworkTimeReference;
		}

		// Built-in Speed-up: the network time through the speed-up's piecewise clock, the same on every rebuild computer of the
		// match. While it is not in use this IS the MLAPI network time (no arithmetic), so the phase clock is exactly the original's.
		private static float Raw()
		{
			return DiceKingdoms.Mods.SpeedUpFeature.Map(MLAPI.NetworkingManager.Singleton.NetworkTime);
		}

		private void ResetSpeed()
		{
			speedFactor = 1f;
			networkTimeReference = 0f;
			scaledNetworkTimeReference = 0f;
		}

		private void UpdateSpeed()
		{
		}

		private void DoSpeed(float factor)
		{
			scaledNetworkTimeReference = DoNetworkTime();
			networkTimeReference = Raw();
			speedFactor = factor;
			Time.timeScale = factor;
		}

		[RegisterCommand(null, Help = "Multiplies time speed.")]
		private static void CommandSpeed(float factor)
		{
			if (instance != null)
			{
				instance.DoSpeed(factor);
			}
		}

		// As in the original: CheckAvailable (fewer than 2 humans, else "Cheats unavailable."), parse, set the speed - local only.
		// Rebuild (built-in Speed-up): with 2+ humans, or with the Speed-up rule on, the HOST's `speed` changes everyone's speed through the
		// synced switch of the vote (refused for others, or when a lobby member lacks Speed-up); a solo match without the rule is unchanged.
		[UsedImplicitly]
		private static void FrontCommandSpeed(CommandArg[] args)
		{
			if (DiceKingdoms.Mods.SpeedUpFeature.HandlesConsole())
			{
				float wanted = args[0].Float;
				if (Terminal.IssuedError)
				{
					return;
				}
				bool done = DiceKingdoms.Mods.SpeedUpFeature.ConsoleSpeed(wanted, out string message);
				Terminal.Log(done ? TerminalLogType.ShellMessage : TerminalLogType.Error, "{0}", message);
				return;
			}
			if (!CheckAvailable())
			{
				return;
			}
			float factor = args[0].Float;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoSpeed(factor);
			}
		}

		// ITurnPhase.Time. Rebuild: without a Cheats instance the unscaled network time is used (the original threw).
		public static float NetworkTime()
		{
			if (instance != null)
			{
				return instance.DoNetworkTime();
			}
			return Raw();
		}

		private void UpdateTimer()
		{
		}

		private void ResetTimer()
		{
		}

		// On -> FAST (0), off -> UNLIMITED (2).
		private void DoTimer(bool value)
		{
			gameState.LobbySettings.timerSpeed.Value = (LobbySettings.TimerSpeed)((value ? 0 : 1) * 2);
		}

		[RegisterCommand(null, Help = "Enables or disables the timer.")]
		private static void CommandTimer(bool value)
		{
			if (instance != null)
			{
				instance.DoTimer(value);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandTimer(CommandArg[] args)
		{
			if (!CheckAvailable())
			{
				return;
			}
			bool value = args[0].Bool;
			if (!Terminal.IssuedError && instance != null)
			{
				instance.DoTimer(value);
			}
		}
	}
}
