using System.Collections.Generic;
using CommandTerminal;
using DiceKingdoms.Game;
using JetBrains.Annotations;
using MLAPI;
using MLAPI.Spawning;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	// Developer console switches and tools. Unlike the cheats these work at any time (no availability check).
	public static class MiscCommands
	{
		public static bool Cinematic { get; private set; }

		public static bool FreeCam { get; private set; }

		public static bool DebugBuild { get; private set; }

		public static bool DebugAttack { get; private set; }

		public static bool DebugLobbies { get; private set; }

		// Cinematic also hides the players' names: every player re-reads its user name.
		private static void SetCinematic(bool active)
		{
			Cinematic = active;
			Player[] players = Object.FindObjectsByType<Player>(FindObjectsSortMode.None);
			for (int i = 0; i < players.Length; i++)
			{
				players[i].UpdateUserName();
			}
		}

		[RegisterCommand(null, Help = "Smooth camera and anonymous players.")]
		private static void CommandCinematic(bool active)
		{
			SetCinematic(active);
		}

		[UsedImplicitly]
		private static void FrontCommandCinematic(CommandArg[] args)
		{
			bool active = args[0].Bool;
			if (!Terminal.IssuedError)
			{
				SetCinematic(active);
			}
		}

		// Help text as in the original (copied from cinematic there).
		[RegisterCommand(null, Help = "Smooth camera and anonymous players.")]
		private static void CommandFreeCam(bool active)
		{
			FreeCam = active;
		}

		[UsedImplicitly]
		private static void FrontCommandFreeCam(CommandArg[] args)
		{
			bool active = args[0].Bool;
			if (!Terminal.IssuedError)
			{
				FreeCam = active;
			}
		}

		[RegisterCommand(null, Help = "Show debug build information.")]
		private static void CommandDebugBuild(bool active)
		{
			DebugBuild = active;
		}

		[UsedImplicitly]
		private static void FrontCommandDebugBuild(CommandArg[] args)
		{
			bool active = args[0].Bool;
			if (!Terminal.IssuedError)
			{
				DebugBuild = active;
			}
		}

		[RegisterCommand(null, Help = "Show debug attack information.")]
		private static void CommandDebugAttack(bool active)
		{
			DebugAttack = active;
		}

		[UsedImplicitly]
		private static void FrontCommandDebugAttack(CommandArg[] args)
		{
			bool active = args[0].Bool;
			if (!Terminal.IssuedError)
			{
				DebugAttack = active;
			}
		}

		[RegisterCommand(null, Help = "Show debug lobbies information.")]
		private static void CommandDebugLobbies(bool active)
		{
			DebugLobbies = active;
		}

		[UsedImplicitly]
		private static void FrontCommandDebugLobbies(CommandArg[] args)
		{
			bool active = args[0].Bool;
			if (!Terminal.IssuedError)
			{
				DebugLobbies = active;
			}
		}

		// Logs every spawned networked object in spawn order.
		[RegisterCommand(null, Help = "Print net order.")]
		private static void CommandPrintNetOrder()
		{
			List<NetworkedObject> spawned = SpawnManager.SpawnedObjectsList;
			for (int i = 0; i < spawned.Count; i++)
			{
				Debug.Log(spawned[i]);
			}
		}

		[UsedImplicitly]
		private static void FrontCommandPrintNetOrder(CommandArg[] args)
		{
			if (!Terminal.IssuedError)
			{
				CommandPrintNetOrder();
			}
		}

		// The local player's island code to the clipboard.
		[RegisterCommand(null, Help = "Save island to clipboard.")]
		private static void CommandSaveIsland()
		{
			GameState gameState = Object.FindFirstObjectByType<GameState>();
			Island island = gameState.islands.Find(IsLocalIsland);
			island.grid.SaveIslandToClipboard();
		}

		private static bool IsLocalIsland(Island island)
		{
			return island.Owner == Player.LocalPlayer;
		}

		[UsedImplicitly]
		private static void FrontCommandSaveIsland(CommandArg[] args)
		{
			if (!Terminal.IssuedError)
			{
				CommandSaveIsland();
			}
		}
	}
}
