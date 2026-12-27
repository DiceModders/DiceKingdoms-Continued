#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using MLAPI.NetworkedVar;
using UnityEngine;

namespace MLAPI
{
    /// <summary>
    /// Rebuild diagnostics for crossplay testing (development builds only, never changes bytes).
    /// Logs every NetworkedVar delta read and dumps the whole message when one fails to decode.
    /// </summary>
    internal static class NetTrace
    {
        static string Describe(NetworkedBehaviour b, int index, INetworkedVar v)
        {
            string owner = b != null ? $"{b.GetType().Name}#{b.NetworkId}/{b.NetworkedObject.GetOrderIndex(b)}" : "?";
            return $"{owner} var[{index}] {v.GetType().Name}<{string.Join(",", Array.ConvertAll(v.GetType().GetGenericArguments(), t => t.Name))}>";
        }

        internal static void DeltaRead(NetworkedBehaviour b, int index, INetworkedVar v, long start, long end)
        {
            Debug.Log($"[NetTrace] delta {Describe(b, index, v)} bytes {start}..{end}");
        }

        internal static void DeltaFailed(NetworkedBehaviour b, int index, INetworkedVar v, Stream stream, long start, Exception e)
        {
            var sb = new StringBuilder();
            sb.Append($"[NetTrace] delta FAILED {Describe(b, index, v)} at byte {start}, stream length {stream.Length}: {e.GetType().Name}\n");
            long keep = stream.Position;
            stream.Position = 0;
            int n = (int)Math.Min(stream.Length, 4096);
            for (int i = 0; i < n; i++)
            {
                int x = stream.ReadByte();
                sb.Append(x.ToString("X2"));
                sb.Append((i & 31) == 31 ? '\n' : ' ');
            }
            stream.Position = keep;
            Debug.LogError(sb.ToString());
        }
    }
}
#endif
