using System;
using System.Collections.Generic;
using System.Globalization;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using DiceKingdoms.Network;
using MLAPI;
using MLAPI.Messaging;
using MLAPI.NetworkedVar;
using MLAPI.NetworkedVar.Collections;
using UnityEngine;
using Utility;
using Utility.Inspector;
using Friend = Steamworks.Friend;
using SteamClient = Steamworks.SteamClient;

namespace DiceKingdoms.Game
{
	public class Player : NetworkedBehaviour
	{
		public readonly struct AIState
		{
			public enum DifficultyLevel
			{
				PASSIVE = 0,
				PEASANT = 1,
				BOURGEOIS = 2,
				GENERAL = 3,
				KING = 4,
				SORCERER = 5
			}

			public enum AIStrategy
			{
				MILITARY = 0,
				WONDER = 1
			}

			public DifficultyLevel Difficulty { get; }

			public AIStrategy Strategy { get; }

			public Technology[] TechnologiesToResearch { get; }

			public BuildingType[] BuildingToPlace { get; }

			public AIState(DifficultyLevel difficulty, AIStrategy strategy)
			{
				Difficulty = difficulty;
				Strategy = strategy;
				TechnologiesToResearch = System.Array.Empty<Technology>();
				BuildingToPlace = System.Array.Empty<BuildingType>();
			}

			public AIState(DifficultyLevel difficulty, AIStrategy strategy, Technology[] technologiesToResearch, BuildingType[] buildingToPlace)
			{
				Difficulty = difficulty;
				Strategy = strategy;
				TechnologiesToResearch = technologiesToResearch;
				BuildingToPlace = buildingToPlace;
			}
		}

		public readonly struct Snapshot
		{
			public ulong InitialOwnerId { get; }

			public AIState? AI { get; }

			public bool IsDefeated { get; }

			public PlayerColor Color { get; }

			public PlayerSkins Skins { get; }

			public string UserName { get; }

			public Vector3 IslandPosition { get; }

			public Snapshot(ulong initialOwnerId, AIState? ai, bool isDefeated, PlayerColor color, PlayerSkins skins, string userName, Vector3 islandPosition)
			{
				InitialOwnerId = initialOwnerId;
				AI = ai;
				IsDefeated = isDefeated;
				Color = color;
				Skins = skins;
				UserName = userName;
				IslandPosition = islandPosition;
			}
		}

		// Lobby start slots (Enumerable.Range(0, 12) in the original).
		private const int START_GAME_SLOTS = 12;

		[SerializeField]
		private PlayerColors playerColors;

		[SerializeField]
		private SkinRegistry skinRegistry;

		// Construction mirrors the original constructor (settings, initial values, order).
		private readonly NetworkedVar<bool> startGameReady = new NetworkedVar<bool>(new NetworkedVarSettings { WritePermission = NetworkedVarPermission.OwnerOnly });

		public readonly NetworkedList<ulong> loadedIslands = new NetworkedList<ulong>(new NetworkedVarSettings { WritePermission = NetworkedVarPermission.OwnerOnly });

		private readonly NetworkedVar<ulong> initialOwnerId = new NetworkedVar<ulong>();

		private readonly NetworkedVar<Opt<AIState>> ai = new NetworkedVar<Opt<AIState>>();

		private readonly NetworkedVar<bool> isDefeated = new NetworkedVar<bool>();

		private readonly NetworkedVar<bool> isAwaited = new NetworkedVar<bool>();

		private readonly NetworkedVar<ulong> ping = CreatePingVar();

		private readonly NetworkedVar<PlayerColor> color = new NetworkedVar<PlayerColor>();

		private readonly NetworkedVar<PlayerSkins> skins = new NetworkedVar<PlayerSkins>();

		private readonly NetworkedVar<int> startGameSlot = new NetworkedVar<int>(-1);

		private NetworkedVar<PlayerColor>.OnValueChangedDelegate onColorChanged;

		private NetworkedVar<Opt<AIState>>.OnValueChangedDelegate onAIChanged;

		public GameState GameState { get; private set; }

		public NetRef<Player> Ref { get; set; }

		public Island Island { get; set; }

		public bool StartGameReady
		{
			get => startGameReady.Value;
			set => startGameReady.Value = value;
		}

		public ulong InitialOwnerId => initialOwnerId.Value;

		public bool IsInitialOwner => !ai.Value.hasValue && initialOwnerId.Value == NetworkingManager.Singleton.LocalClientId;

		public bool IsConnected => NetworkedObject.OwnerClientId == initialOwnerId.Value;

		public bool IsAI => ai.Value.hasValue;

		public AIState? AI
		{
			get => ai.Value;
			set => ai.Value = value;
		}

		public bool IsDefeated
		{
			get => isDefeated.Value;
			set => isDefeated.Value = value;
		}

		public bool IsAwaited
		{
			get => isAwaited.Value;
			set => isAwaited.Value = value;
		}

		public ulong Ping
		{
			get => ping.Value;
			private set => ping.Value = value;
		}

		public PlayerInventory Inventory { get; set; }

		public static Player LocalPlayer { get; set; }

		public string UserName { get; private set; }

		public PlayerColor Color => color.Value;

		public PlayerSkins Skins => skins.Value;

		public Team Team => color.Value.Team;

		public int StartGameSlot => startGameSlot.Value;

		private static NetworkedVar<ulong> CreatePingVar()
		{
			NetworkedVar<ulong> var = new NetworkedVar<ulong>();
			var.Settings.SendTickrate = 1f;
			return var;
		}

		protected void Awake()
		{
			GameState = FindObjectOfType<GameState>();
		}

		public override void NetworkStart()
		{
			base.NetworkStart();
			if (IsServer)
			{
				// Fresh spawn (a restored player already has a color): pick identity and lobby defaults.
				if (color.Value == null)
				{
					List<Player> players = GameState.Players;
					initialOwnerId.Value = ai.Value.hasValue ? AssignAIInitialOwnerId() : OwnerClientId;
					color.Value = GameState.random.NextSample(FreeColors(players));
					skins.Value = new PlayerSkins(GameState.random.NextSample(Inventory.UnlockedCivilizations), skinRegistry);
					if (startGameSlot.Value < 0)
					{
						startGameSlot.Value = FirstFreeSlot(players);
					}
					GameState.AddPlayer(this);
				}
			}
			else
			{
				GameState.AddPlayer(this);
			}
			if (!ai.Value.hasValue && initialOwnerId.Value == NetworkingManager.Singleton.LocalClientId)
			{
				LocalPlayer = this;
			}
			UpdateUserName();
			onColorChanged ??= (_, _) => UpdateUserName();
			onAIChanged ??= (_, _) => UpdateUserName();
			color.OnValueChanged += onColorChanged;
			ai.OnValueChanged += onAIChanged;
		}

		// AI ids count down from ulong.MaxValue, skipping ids already in use.
		private ulong AssignAIInitialOwnerId()
		{
			List<Player> players = GameState.Players;
			ulong id = ulong.MaxValue;
			while (IsInitialOwnerIdTaken(players, id))
			{
				id--;
			}
			return id;
		}

		private static bool IsInitialOwnerIdTaken(List<Player> players, ulong id)
		{
			for (int i = 0; i < players.Count; i++)
			{
				if (players[i].InitialOwnerId == id)
				{
					return true;
				}
			}
			return false;
		}

		// Colors.Except(players' colors).ToArray(): palette order, distinct.
		private PlayerColor[] FreeColors(List<Player> players)
		{
			PlayerColor[] colors = playerColors.Colors;
			List<PlayerColor> free = new List<PlayerColor>(colors.Length);
			for (int i = 0; i < colors.Length; i++)
			{
				PlayerColor candidate = colors[i];
				if (!IsColorTaken(players, candidate) && !free.Contains(candidate))
				{
					free.Add(candidate);
				}
			}
			return free.ToArray();
		}

		private static bool IsColorTaken(List<Player> players, PlayerColor candidate)
		{
			for (int i = 0; i < players.Count; i++)
			{
				if (players[i].color.Value == candidate)
				{
					return true;
				}
			}
			return false;
		}

		// Range(0, 12).Except(players' slots).First(); throws like First() when all are taken.
		private static int FirstFreeSlot(List<Player> players)
		{
			for (int slot = 0; slot < START_GAME_SLOTS; slot++)
			{
				if (!IsSlotTaken(players, slot))
				{
					return slot;
				}
			}
			throw new InvalidOperationException("Sequence contains no elements");
		}

		private static bool IsSlotTaken(List<Player> players, int slot)
		{
			for (int i = 0; i < players.Count; i++)
			{
				if (players[i].startGameSlot.Value == slot)
				{
					return true;
				}
			}
			return false;
		}

		protected void Update()
		{
			if (!IsServer)
			{
				return;
			}
			// Half the transport RTT of the owning connection; 0 while someone else holds the player.
			// Sampled every frame like the original; the var only sends once per second (SendTickrate 1).
			ulong owner = initialOwnerId.Value;
			ping.Value = OwnerClientId == owner
				? NetworkingManager.Singleton.NetworkConfig.NetworkTransport.GetCurrentRtt(owner) / 2
				: 0uL;
		}

		public void UpdateUserName()
		{
			AIState? state = ai.Value;
			if (state.HasValue)
			{
				string difficulty = state.Value.Difficulty.ToString().ToLowerInvariant();
				SetUserName(color.Value.Name + " " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(difficulty));
			}
			else if (SteamClient.IsValid && !MiscCommands.Cinematic)
			{
				SetUserName(new Friend(initialOwnerId.Value).Name);
			}
			else
			{
				SetUserName(color.Value.Name);
			}
		}

		private void SetUserName(string value)
		{
			UserName = value;
			name = UserName;
		}

		[ServerRPC(RequireOwnership = true)]
		private void NextColorRPC()
		{
			NextColor();
		}

		public void NextColor()
		{
			if (!IsServer)
			{
				InvokeServerRpc(NextColorRPC);
				return;
			}
			if (GameState.GameStarted)
			{
				return;
			}
			PlayerColor[] colors = playerColors.Colors;
			List<Player> players = GameState.Players;
			if (colors.Length == players.Count)
			{
				return;
			}
			int index = Array.IndexOf(colors, color.Value);
			do
			{
				index = (index + 1) % colors.Length;
			}
			while (IsColorTaken(players, colors[index]));
			color.Value = colors[index];
		}

		/// <summary>Rebuild (built-in mods): the skins registry the player's skins are built with.</summary>
		public SkinRegistry SkinRegistry => skinRegistry;

		/// <summary>Rebuild (built-in mods): server-side skins change (civilization guard). Same NetworkedVar as the castle click.</summary>
		public void SetSkins(PlayerSkins value)
		{
			if (IsServer && value != null)
			{
				skins.Value = value;
			}
		}

		public void SetColor(PlayerColor color)
		{
			if (IsServer)
			{
				this.color.Value = color;
			}
		}

		[ServerRPC(RequireOwnership = true)]
		private void NextCivilizationRPC()
		{
			NextCivilization();
		}

		public void NextCivilization()
		{
			if (!IsServer)
			{
				InvokeServerRpc(NextCivilizationRPC);
				return;
			}
			if (GameState.GameStarted)
			{
				return;
			}
			// Built-in mods: mod civilizations everybody has follow the last unlocked one (ModCore's castle cycle).
			if (DiceKingdoms.Mods.ModCivilizations.TryNextCivilization(this, skinRegistry, out PlayerSkins modSkins))
			{
				skins.Value = modSkins;
				return;
			}
			Civilization[] unlocked = Inventory.UnlockedCivilizations;
			int index = (Array.IndexOf(unlocked, skins.Value.Civilization) + 1) % unlocked.Length;
			skins.Value = new PlayerSkins(unlocked[index], skinRegistry);
		}

		[ServerRPC(RequireOwnership = true)]
		private void JoinStartGameSlotRPC(int slot)
		{
			JoinStartGameSlot(slot);
		}

		public void JoinStartGameSlot(int slot)
		{
			if (!IsServer)
			{
				InvokeServerRpc(JoinStartGameSlotRPC, slot);
				return;
			}
			if (!GameState.GameStarted && !IsSlotTaken(GameState.Players, slot))
			{
				startGameSlot.Value = slot;
			}
		}

		public void TestInit(string username, PlayerColor color, Civilization civilization, SkinRegistry skinRegistry)
		{
			UserName = username;
			this.color.Value = color;
			initialOwnerId.Value = unchecked((ulong)(long)color.Index);
			skins.Value = new PlayerSkins(civilization, skinRegistry);
			Ref = new NetRef<Player>
			{
				Id = unchecked((ulong)(long)username.GetHashCode()),
				Value = this
			};
		}

		public void Acknowledge(Acknowledgeable acknowledgeable)
		{
			InvokeServerRpc(AcknowledgeRPC, acknowledgeable);
		}

		[ServerRPC(RequireOwnership = true)]
		private void AcknowledgeRPC(Acknowledgeable acknowledgeable)
		{
			acknowledgeable.Acknowledge(OwnerClientId);
		}

		public void Chat(string message)
		{
			InvokeServerRpc(ChatRPC, message);
		}

		[ServerRPC(RequireOwnership = true)]
		private void ChatRPC(string message)
		{
			if (message.Trim() == string.Empty)
			{
				return;
			}
			GameState.chat.AddMessage(new StructuredText((FormattableString)$"{this}: {message}"));
		}

		public Snapshot ExportSnapshot()
		{
			return new Snapshot(initialOwnerId.Value, ai.Value, isDefeated.Value, color.Value, skins.Value, UserName,
				GameState.Island(this).transform.position);
		}

		public void ImportSnapshot(Snapshot snapshot)
		{
			initialOwnerId.Value = snapshot.InitialOwnerId;
			ai.Value = snapshot.AI;
			isDefeated.Value = snapshot.IsDefeated;
			color.Value = snapshot.Color;
			skins.Value = snapshot.Skins;
			UserName = snapshot.UserName;
		}
	}
}
