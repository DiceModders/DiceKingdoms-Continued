using DiceKingdoms.Network;
using MLAPI;
using MLAPI.NetworkedVar;

namespace DiceKingdoms.Game
{
	public class Island : NetworkedBehaviour
	{
		private readonly NetworkedVar<Player> owner = new NetworkedVar<Player>();

		public IslandGrid grid;

		public Statistics statistics;

		public PlayerSkins skinsOverride;

		public GameState GameState { get; private set; }

		public Player Owner
		{
			get => owner.Value;
			set => owner.Value = value;
		}

		public PlayerSkins Skins => skinsOverride ?? owner.Value.Skins;

		protected void Awake()
		{
			GameState = FindObjectOfType<GameState>();
		}

		protected void Start()
		{
			if (IsServer)
			{
				Recompute();
			}
		}

		public override void NetworkStart()
		{
			base.NetworkStart();
			Player player = owner.Value;
			name = player.name;
			if (player.IsInitialOwner)
			{
				FindObjectOfType<global::DiceKingdoms.Interface.Interface>().Island = this;
			}
			player.Island = this;
			if (IsClient)
			{
				// Tells the server this client has this island loaded.
				Player.LocalPlayer.loadedIslands.Add(OwnerClientId);
			}
		}

		public void Recompute()
		{
			RecomputeStorageCapacities();
			grid.RecomputeUnlockedSoldierFamilies();
		}

		public void Sync()
		{
			SnapshotStore.Key key = GameState.SnapshotKey(owner.Value);
			grid.SendSync(key);
			statistics.SendSync(key);
		}

		// Capacity = sum of every building type's storage capacity.
		private void RecomputeStorageCapacities()
		{
			ResourceAmount capacity = ResourceAmount.ZERO;
			foreach (Building building in grid.Buildings)
			{
				capacity += building.type.storageCapacity;
			}
			statistics.SetCapacity(capacity);
		}

		public void Free()
		{
			grid.Free();
			IPhaseData[] phases = GetComponentsInChildren<IPhaseData>();
			for (int i = 0; i < phases.Length; i++)
			{
				phases[i].Exit();
			}
		}
	}
}
