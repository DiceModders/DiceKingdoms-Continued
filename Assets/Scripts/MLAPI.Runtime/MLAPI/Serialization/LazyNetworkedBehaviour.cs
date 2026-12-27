using System.IO;
using MLAPI.Serialization.Pooled;
using MLAPI.Spawning;

namespace MLAPI.Serialization
{
    // fork: type added by the game's MLAPI fork (not in stock 12.1.7).
    // Wire format: UInt64Packed networkId, then UInt16Packed behaviourId.
    /// <summary>
    /// A NetworkedBehaviour reference that is sent as its network id and behaviour index
    /// and resolved from the spawned objects the first time its value is read
    /// </summary>
    /// <typeparam name="T">The NetworkedBehaviour type referenced</typeparam>
    public class LazyNetworkedBehaviour<T> : IBitWritable where T : NetworkedBehaviour
    {
        private ulong networkedID;
        private ushort behaviourID;
        private T cachedValue;

        /// <summary>
        /// The referenced behaviour, or null when its object is not spawned here
        /// </summary>
        public T Value
        {
            get
            {
                if (cachedValue == null)
                {
                    if (!SpawnManager.SpawnedObjects.ContainsKey(networkedID))
                        return null;

                    cachedValue = (T)SpawnManager.SpawnedObjects[networkedID].GetBehaviourAtOrderIndex(behaviourID);
                }

                return cachedValue;
            }
            set
            {
                cachedValue = value;
                networkedID = value.NetworkId;
                behaviourID = value.GetBehaviourId();
            }
        }

        /// <inheritdoc />
        public void Read(Stream stream)
        {
            using (PooledBitReader reader = PooledBitReader.Get(stream))
            {
                networkedID = reader.ReadUInt64Packed();
                behaviourID = reader.ReadUInt16Packed();
                cachedValue = null;
            }
        }

        /// <inheritdoc />
        public void Write(Stream stream)
        {
            using (PooledBitWriter writer = PooledBitWriter.Get(stream))
            {
                writer.WriteUInt64Packed(networkedID);
                writer.WriteUInt16Packed(behaviourID);
            }
        }
    }
}
