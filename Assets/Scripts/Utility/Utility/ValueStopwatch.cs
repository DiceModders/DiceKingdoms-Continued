using System;

namespace Utility
{
	public readonly struct ValueStopwatch
	{
		private static readonly double timestampToTicks;

		private readonly long startTimestamp;

		public bool IsActive => false;

		public TimeSpan Elapsed => default;

		private ValueStopwatch(long startTimestamp)
		{
			this.startTimestamp = 0L;
		}

		public static ValueStopwatch StartNew()
		{
			return default;
		}

		private static long GetTimestamp()
		{
			return 0L;
		}

		private static TimeSpan GetElapsedTime(long startTimestamp, long endTimestamp)
		{
			return default;
		}
	}
}
