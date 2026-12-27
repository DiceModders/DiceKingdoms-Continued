using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MLAPI.Transports;
using MLAPI.Transports.Tasks;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Utility.Steamworks
{
    /// <summary>
    /// MLAPI transport over Steam Networking Sockets (relay, virtual port 0).
    /// Wire-compatible with the original game's transport:
    ///  - every message is [1 byte channel index] + payload, sent Reliable on lane 0;
    ///  - channel 0 = PING, 1 = PONG (1 byte ping id), then MLAPI_CHANNELS in array order;
    ///  - PING is answered with a PONG carrying the same id; RTT = 0.95 * old + 0.05 * sample;
    ///  - pings go to every connected peer every 0.5 s (real time);
    ///  - ServerClientId = the host's SteamId on both host and clients.
    /// Rewritten without per-message allocations: pooled receive buffers, one reusable send buffer,
    /// struct event queue, ping/pong handled straight from the socket callbacks.
    /// </summary>
    public class SteamworksTransport : Transport
    {
        const int VirtualPort = 0;
        const byte PingChannel = 0;
        const byte PongChannel = 1;
        const float PingPeriod = 0.5f;
        const float RttSampleWeight = 0.05f;
        const float DisconnectReasonLifetime = 10f;
        const int ReceiveBatch = 32;

        public ulong connectToSteamId;
        public Func<SteamId, Task<bool>> acceptClientAsync;

        static float lastClientDisconnectReasonTime = float.NegativeInfinity;
        static NetConnectionEnd lastClientDisconnectReason;

        /// <summary>Why the local client was last disconnected; kept for 10 seconds.</summary>
        public static NetConnectionEnd? LastClientDisconnectReason
        {
            get => Time.time < lastClientDisconnectReasonTime + DisconnectReasonLifetime ? lastClientDisconnectReason : (NetConnectionEnd?)null;
            private set
            {
                if (value == null) { lastClientDisconnectReasonTime = float.NegativeInfinity; return; }
                lastClientDisconnectReasonTime = Time.time;
                lastClientDisconnectReason = value.Value;
            }
        }

        struct PendingEvent
        {
            public NetEventType Type;
            public ulong Peer;
            public byte[] Buffer; // pooled; [0] = channel index
            public int Length;
        }

        readonly Queue<PendingEvent> events = new Queue<PendingEvent>(64);
        readonly Dictionary<ulong, Connection> connections = new Dictionary<ulong, Connection>();
        readonly Dictionary<ulong, float> rtt = new Dictionary<ulong, float>();
        readonly Dictionary<string, byte> channelIds = new Dictionary<string, byte>(StringComparer.Ordinal);
        readonly List<string> channelNames = new List<string>(16);
        readonly long[] pingSentAt = new long[256];

        ulong serverId;
        Server server;
        Client client;
        SocketTask clientTask;
        byte[] sendBuffer = new byte[1024];
        byte[] lastPolled;
        byte nextPingId;
        Coroutine pingRoutine;
        WaitForSecondsRealtime pingWait;

        public override ulong ServerClientId => serverId;

        public override void Init()
        {
            channelIds.Clear();
            channelNames.Clear();
            Register("PING");
            Register("PONG");
            foreach (var channel in MLAPI_CHANNELS) Register(channel.Name);
            pingWait ??= new WaitForSecondsRealtime(PingPeriod);
        }

        void Register(string name)
        {
            if (channelIds.ContainsKey(name)) return;
            channelIds.Add(name, (byte)channelNames.Count);
            channelNames.Add(name);
        }

        // ------------------------------------------------------------------ start / stop

        public override SocketTasks StartServer()
        {
            serverId = SteamClient.SteamId;
            server = SteamNetworkingSockets.CreateRelaySocket<Server>(VirtualPort);
            server.Owner = this;
            StartPings();
            return SocketTask.Done.AsTasks();
        }

        public override SocketTasks StartClient()
        {
            serverId = connectToSteamId;
            client = SteamNetworkingSockets.ConnectRelay<Client>(serverId, VirtualPort);
            client.Owner = this;
            clientTask = SocketTask.Working;
            StartPings();
            return clientTask.AsTasks();
        }

        public override void Shutdown()
        {
            StopPings();
            if (server != null) { server.Close(); server = null; }
            if (client != null) { client.Close(false, 0, "Shutdown"); client = null; }
            connections.Clear();
            rtt.Clear();
            while (events.Count > 0) Release(events.Dequeue().Buffer);
            Release(lastPolled);
            lastPolled = null;
        }

        public override void DisconnectRemoteClient(ulong clientId)
        {
            if (server == null || !connections.TryGetValue(clientId, out var connection)) return;
            connection.Close();
            connections.Remove(clientId);
            rtt.Remove(clientId);
        }

        public override void DisconnectLocalClient()
        {
            client?.Close();
        }

        public override ulong GetCurrentRtt(ulong clientId) =>
            rtt.TryGetValue(clientId, out var seconds) ? (ulong)(seconds * 1000f) : 0ul;

        // ------------------------------------------------------------------ send

        public override void Send(ulong clientId, ArraySegment<byte> data, string channelName)
        {
            if (!channelIds.TryGetValue(channelName, out var channel))
                throw new ArgumentException($"Channel {channelName} is not registered", nameof(channelName));
            var result = SendRaw(clientId, channel, data.Array, data.Offset, data.Count);
            if (result != Result.OK)
                Debug.LogWarning($"[SteamworksTransport] send to {clientId} on {channelName} failed: {result}");
        }

        bool TryGetConnection(ulong peer, out Connection connection)
        {
            if (server != null) return connections.TryGetValue(peer, out connection);
            if (client != null) { connection = client.Connection; return true; }
            connection = default;
            return false;
        }

        Result SendRaw(ulong clientId, byte channel, byte[] data, int offset, int count)
        {
            if (!TryGetConnection(clientId, out var connection)) return Result.NoConnection;
            int length = count + 1;
            if (sendBuffer.Length < length) sendBuffer = new byte[Mathf.NextPowerOfTwo(length)];
            sendBuffer[0] = channel;
            if (count > 0) Buffer.BlockCopy(data, offset, sendBuffer, 1, count);
            return connection.SendMessage(sendBuffer, 0, length, SendType.Reliable, 0);
        }

        Result SendByte(ulong peer, byte channel, byte value)
        {
            if (!TryGetConnection(peer, out var connection)) return Result.NoConnection;
            sendBuffer[0] = channel;
            sendBuffer[1] = value;
            return connection.SendMessage(sendBuffer, 0, 2, SendType.Reliable, 0);
        }

        // ------------------------------------------------------------------ receive

        public override NetEventType PollEvent(out ulong clientId, out string channelName, out ArraySegment<byte> payload, out float receiveTime)
        {
            // MLAPI handles each payload before polling again, so the previous buffer can go back to the pool.
            Release(lastPolled);
            lastPolled = null;
            receiveTime = Time.realtimeSinceStartup;

            if (events.Count == 0)
            {
                if (server != null) server.Receive(ReceiveBatch);
                else client?.Receive(ReceiveBatch);
            }

            while (events.Count > 0)
            {
                var e = events.Dequeue();
                clientId = e.Peer;
                if (e.Type != NetEventType.Data)
                {
                    channelName = null;
                    payload = default;
                    return e.Type;
                }
                byte channel = e.Buffer[0];
                if (channel >= channelNames.Count) { Release(e.Buffer); continue; } // unknown channel: dropped, as before
                lastPolled = e.Buffer;
                channelName = channelNames[channel];
                payload = new ArraySegment<byte>(e.Buffer, 1, e.Length - 1);
                return NetEventType.Data;
            }

            clientId = 0;
            channelName = null;
            payload = default;
            return NetEventType.Nothing;
        }

        void OnMessage(ulong peer, IntPtr data, int size)
        {
            if (size <= 0) return;
            if (size == 2)
            {
                byte channel = Marshal.ReadByte(data);
                if (channel == PingChannel) { SendByte(peer, PongChannel, Marshal.ReadByte(data, 1)); return; }
                if (channel == PongChannel) { OnPong(peer, Marshal.ReadByte(data, 1)); return; }
            }
            var buffer = ArrayPool<byte>.Shared.Rent(size);
            Marshal.Copy(data, buffer, 0, size);
            events.Enqueue(new PendingEvent { Type = NetEventType.Data, Peer = peer, Buffer = buffer, Length = size });
        }

        void Enqueue(NetEventType type, ulong peer) => events.Enqueue(new PendingEvent { Type = type, Peer = peer });

        static void Release(byte[] buffer)
        {
            if (buffer != null) ArrayPool<byte>.Shared.Return(buffer);
        }

        // ------------------------------------------------------------------ ping

        void StartPings()
        {
            StopPings();
            pingWait ??= new WaitForSecondsRealtime(PingPeriod);
            pingRoutine = StartCoroutine(PingLoop());
        }

        void StopPings()
        {
            if (pingRoutine != null) StopCoroutine(pingRoutine);
            pingRoutine = null;
        }

        IEnumerator PingLoop()
        {
            while (true)
            {
                byte id = nextPingId++;
                pingSentAt[id] = Stopwatch.GetTimestamp();
                if (server != null)
                {
                    foreach (var peer in connections.Keys) SendByte(peer, PingChannel, id);
                }
                else if (client != null && client.Connected)
                {
                    SendByte(serverId, PingChannel, id);
                }
                yield return pingWait;
            }
        }

        void OnPong(ulong peer, byte id)
        {
            float sample = (float)((Stopwatch.GetTimestamp() - pingSentAt[id]) / (double)Stopwatch.Frequency);
            rtt[peer] = rtt.TryGetValue(peer, out var old) ? old * (1f - RttSampleWeight) + sample * RttSampleWeight : sample;
        }

        // ------------------------------------------------------------------ Steam socket callbacks

        sealed class Server : SocketManager
        {
            public SteamworksTransport Owner;

            public override void OnConnecting(Connection connection, ConnectionInfo info) => Resolve(connection, info.Identity.SteamId);

            async void Resolve(Connection connection, SteamId steamId)
            {
                var accept = Owner.acceptClientAsync;
                bool ok;
                try { ok = accept == null || await accept(steamId); }
                catch (Exception e) { Debug.LogException(e); ok = false; }
                if (ok) connection.Accept();
                else connection.Close(false, 0, "Connection refused");
            }

            public override void OnConnected(Connection connection, ConnectionInfo info)
            {
                ulong id = info.Identity.SteamId;
                Owner.connections[id] = connection;
                Owner.Enqueue(NetEventType.Connect, id);
            }

            public override void OnDisconnected(Connection connection, ConnectionInfo info)
            {
                ulong id = info.Identity.SteamId;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                Debug.Log($"[SteamworksTransport] client {id} disconnected: {info.EndReason}");
#endif
                connection.Close();
                Owner.connections.Remove(id);
                Owner.rtt.Remove(id);
                Owner.Enqueue(NetEventType.Disconnect, id);
            }

            public override void OnMessage(Connection connection, NetIdentity identity, IntPtr data, int size, long messageNum, long recvTime, int channel) =>
                Owner.OnMessage(identity.SteamId, data, size);
        }

        sealed class Client : ConnectionManager
        {
            public SteamworksTransport Owner;

            public override void OnConnected(ConnectionInfo info)
            {
                base.OnConnected(info);
                Owner.Enqueue(NetEventType.Connect, Owner.serverId);
                var task = Owner.clientTask;
                if (task != null) { task.IsDone = true; task.Success = true; }
            }

            public override void OnDisconnected(ConnectionInfo info)
            {
                base.OnDisconnected(info);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                Debug.Log($"[SteamworksTransport] disconnected from {Owner.serverId}: {info.EndReason}");
#endif
                LastClientDisconnectReason = info.EndReason;
                Owner.rtt.Remove(Owner.serverId);
                Owner.Enqueue(NetEventType.Disconnect, Owner.serverId);
                var task = Owner.clientTask;
                if (task != null && !task.IsDone) { task.IsDone = true; task.Success = false; task.Message = info.EndReason.ToString(); }
            }

            public override void OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel) =>
                Owner.OnMessage(Owner.serverId, data, size);
        }
    }
}
