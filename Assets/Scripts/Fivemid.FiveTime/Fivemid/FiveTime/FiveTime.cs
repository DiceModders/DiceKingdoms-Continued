using System;
using System.Threading;
using System.Threading.Tasks;

namespace Fivemid.FiveTime
{
	/// <summary>
	/// NTP-corrected UTC clock. Lobby keep-alives compare this time between players
	/// (10 s window), so every client must use the same correction as the original game.
	/// </summary>
	public static class FiveTime
	{
		private static string[] hosts;

		private static long deltaTimeTicks;

		private static readonly TimeSpan refreshPeriod = TimeSpan.FromMinutes(1.0);

		private const int ATTEMPTS = 4;

		private static readonly TimeSpan firstRetryDelay = TimeSpan.FromSeconds(1.0);

		private static CancellationTokenSource stop;

		public static bool Initialized { get; private set; }

		/// <summary>True once at least one NTP answer has been applied.</summary>
		public static bool Synchronized { get; private set; }

		public static TimeSpan DeltaTime => new TimeSpan(Interlocked.Read(ref deltaTimeTicks));

		public static DateTime UtcTime => DateTime.UtcNow + DeltaTime;

		public static event Action<TimeSpan> Refreshed;

		/// <summary>
		/// Sets the correction only while no NTP answer has set one (built-in Fixes: Steam server time when NTP is unreachable); a later NTP answer
		/// replaces it. Returns false when a correction was already there.
		/// </summary>
		public static bool SetFallbackCorrection(TimeSpan delta)
		{
			return Interlocked.CompareExchange(ref deltaTimeTicks, delta.Ticks, 0L) == 0L;
		}

		private static volatile string fallback;
		private static int fallbackWarned;

		/// <summary>
		/// Rebuild: the name of the time source standing in while NTP has not answered (built-in Fixes: "Steam's server time", set once it checked
		/// or corrected the clock); null = none. While set and NTP never answered, a failed NTP round logs one warning instead of an error.
		/// </summary>
		public static string Fallback
		{
			get => fallback;
			set => fallback = value;
		}

		public static void Initialize(params string[] hosts)
		{
			if (Initialized)
			{
				UnityEngine.Debug.LogError("FiveTime is already initialized.");
				return;
			}
			if (hosts == null || hosts.Length == 0)
				throw new ArgumentException("At least one NTP host is required.", nameof(hosts));

			FiveTime.hosts = (string[])hosts.Clone();
			Initialized = true;
			stop = new CancellationTokenSource();
			_ = Task.Run(() => RefreshLoop(stop.Token));
#if UNITY_5_3_OR_NEWER
			UnityEngine.Application.quitting += Shutdown;
#endif
		}

		public static void Shutdown()
		{
			stop?.Cancel();
			stop = null;
		}

		private static async Task<Exception> Refresh(string host, CancellationToken cancel)
		{
			try
			{
				TimeSpan delta = await NtpClient.GetDeltaTimeAsync(host, cancel).ConfigureAwait(false);
				Interlocked.Exchange(ref deltaTimeTicks, delta.Ticks);
				Synchronized = true;
				Refreshed?.Invoke(delta);
				return null;
			}
			catch (OperationCanceledException) when (cancel.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception exception)
			{
				return exception;
			}
		}

		private static async Task<Exception> RefreshRetried(string host, CancellationToken cancel)
		{
			Exception exception = null;
			TimeSpan retryDelay = firstRetryDelay;
			for (int i = 0; i < ATTEMPTS; i++)
			{
				exception = await Refresh(host, cancel).ConfigureAwait(false);
				if (exception == null)
					return null;
				await Task.Delay(retryDelay, cancel).ConfigureAwait(false);
				retryDelay += retryDelay;
			}
			return exception;
		}

		private static async Task RefreshLoop(CancellationToken cancel)
		{
			int hostIndex = 0;
			try
			{
				while (!cancel.IsCancellationRequested)
				{
					string host = hosts[hostIndex];
					Exception exception = await RefreshRetried(host, cancel).ConfigureAwait(false);
					if (exception != null)
					{
						// Original: Debug.LogError after every 4 failed tries of a host, again every round.
						// Rebuild: while another time source stands in (built-in Fixes: Steam's server time) and NTP never answered, one warning
						// instead of a red error every round; the original error otherwise.
						string standIn = Fallback;
						if (standIn != null && !Synchronized)
						{
							if (Interlocked.Exchange(ref fallbackWarned, 1) == 0)
								UnityEngine.Debug.LogWarning($"Internet time unavailable ({host}: {exception.Message}); using {standIn} instead. Still trying quietly.");
						}
						else
							UnityEngine.Debug.LogError($"Failed to refresh time from {host}: {exception.Message}");
						hostIndex = (hostIndex + 1) % hosts.Length;
						continue;
					}
					if (hostIndex != 0)
					{
						// Move the working host to the front, like the original.
						(hosts[0], hosts[hostIndex]) = (hosts[hostIndex], hosts[0]);
						hostIndex = 0;
					}
					await Task.Delay(refreshPeriod, cancel).ConfigureAwait(false);
				}
			}
			catch (OperationCanceledException)
			{
			}
		}
	}
}
