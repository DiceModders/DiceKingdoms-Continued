using DiceKingdoms.Network;
using MLAPI.Messaging;

namespace DiceKingdoms.Game
{
	// Base of IslandGrid and Statistics: the host pushes the full state (T) to every client after each phase;
	// clients store it as a snapshot, apply it and acknowledge. WIRE: RPC names and parameter order are frozen.
	public abstract class IslandSyncedBehaviour<T> : Acknowledgeable
	{
		protected abstract T Data { get; }

		// Host: wait for every observer again, keep the snapshot, broadcast (reliable, default channel).
		public void SendSync(SnapshotStore.Key key)
		{
			Reset();
			T data = Data;
			StoreSnapshot(key, data);
			InvokeClientRpcOnEveryone(Sync, key, data);
		}

		[ClientRPC]
		private void Sync(SnapshotStore.Key key, T data)
		{
			StoreSnapshot(key, data);
			ApplySync(data);
			Player.LocalPlayer.Acknowledge(this);
		}

		public T BuildSnapshot()
		{
			return Data;
		}

		// Host (migration/rejoin): resend a stored state to one client, no acknowledgement.
		public void RestoreSnapshot(SnapshotStore.Key key, T data, Player clientPlayer)
		{
			InvokeClientRpcOnClient(RestoreSnapshotRPC, clientPlayer.InitialOwnerId, key, data);
		}

		[ClientRPC]
		private void RestoreSnapshotRPC(SnapshotStore.Key key, T data)
		{
			StoreSnapshot(key, data);
			ApplySync(data);
		}

		public abstract void ApplySync(T data);

		protected abstract void StoreSnapshot(SnapshotStore.Key key, T data);
	}
}
