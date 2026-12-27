using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Minimal SNTP client (RFC 4330). Returns the offset to add to the local UTC clock.
/// Same maths as the original: ((serverReceive - clientSend) + (serverTransmit - clientReceive)) / 2.
/// </summary>
public static class NtpClient
{
	private static readonly DateTime ntpTimeStart = new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private const long TPS = TimeSpan.TicksPerSecond;

	private const int PORT = 123;

	private const int PACKET_SIZE = 48;

	private const int TIMEOUT_MS = 3000;

	public static TimeSpan GetDeltaTime(string host) => GetDeltaTimeAsync(host).GetAwaiter().GetResult();

	public static async Task<TimeSpan> GetDeltaTimeAsync(string host, CancellationToken cancel = default)
	{
		IPAddress[] addresses = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
		if (addresses.Length == 0)
			throw new SocketException((int)SocketError.HostNotFound);

		IPEndPoint endPoint = new IPEndPoint(addresses[0], PORT);
		using Socket socket = new Socket(endPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
		timeout.CancelAfter(TIMEOUT_MS);

		byte[] buffer = new byte[PACKET_SIZE];
		buffer[0] = 0x1B; // LI = 0, VN = 3, Mode = 3 (client)

		await socket.ConnectAsync(endPoint).ConfigureAwait(false);
		DateTime sent = DateTime.UtcNow;
		await socket.SendAsync(new ArraySegment<byte>(buffer), SocketFlags.None).ConfigureAwait(false);

		Task<int> receive = socket.ReceiveAsync(new ArraySegment<byte>(buffer), SocketFlags.None);
		Task finished = await Task.WhenAny(receive, Task.Delay(Timeout.Infinite, timeout.Token)).ConfigureAwait(false);
		if (finished != receive)
			throw new TimeoutException($"NTP {host} timed out");
		int read = await receive.ConfigureAwait(false);
		DateTime received = DateTime.UtcNow;
		if (read < PACKET_SIZE)
			throw new InvalidOperationException($"NTP {host} short reply ({read} bytes)");

		return ComputeDelta(buffer, sent, received);
	}

	private static TimeSpan ComputeDelta(byte[] buffer, DateTime sent, DateTime received)
	{
		ReadOnlySpan<byte> span = buffer;
		DateTime serverReceive = ReadTimeInNtpBuffer(span, 0x20);
		DateTime serverTransmit = ReadTimeInNtpBuffer(span, 0x28);
		return ((serverReceive - sent) + (serverTransmit - received)) / 2;
	}

	private static DateTime ReadTimeInNtpBuffer(in ReadOnlySpan<byte> buffer, int offset)
	{
		ulong seconds = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(offset, 4));
		ulong fraction = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(offset + 4, 4));
		long ticks = (long)(seconds * TPS + (fraction * TPS >> 32));
		return ntpTimeStart.AddTicks(ticks);
	}
}
