using System;
using JetBrains.Annotations;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	[Serializable]
	public class VideoSettings : SettingSet
	{
		public enum Quality
		{
			LOW = 0,
			HIGH = 1
		}

		public enum FullScreenMode
		{
			WINDOWED = 0,
			BORDERLESS = 1,
			EXCLUSIVE = 2
		}

		[Serializable]
		public struct ScreenResolution : IComparable<ScreenResolution>
		{
			public int width;

			public int height;

			public override string ToString()
			{
				return string.Format("{0} × {1}", width, height);
			}

			// Width first, then height.
			public int CompareTo(ScreenResolution other)
			{
				int byWidth = width.CompareTo(other.width);
				return byWidth != 0 ? byWidth : height.CompareTo(other.height);
			}
		}

		private const float MIN_FRAME_RATE = 10f;

		private const float MAX_FRAME_RATE = 240f;

		[Header("quality")]
		[UsedImplicitly]
		[InspectorName("quality")]
		public Setting<Quality> quality;

		[Header("screen")]
		[UsedImplicitly]
		[InspectorName("fullscreen-mode")]
		public Setting<FullScreenMode> fullScreenMode;

		[InspectorName("resolution")]
		[UsedImplicitly]
		public Setting<ScreenResolution> screenResolution;

		[UsedImplicitly]
		[InspectorName("frame-rate-limit")]
		public Setting<float> frameRateLimit;

		[UsedImplicitly]
		[InspectorName("v-sync")]
		public Setting<bool> vSync;

		// The apply delegates live in the constructor (Unity deserializes the values into these instances).
		public VideoSettings()
		{
			quality = new Setting<Quality>(ApplyQuality);
			fullScreenMode = new Setting<FullScreenMode>(ApplyFullScreenMode);
			screenResolution = new Setting<ScreenResolution>(ApplyScreenResolution);
			frameRateLimit = new Setting<float>(ApplyFrameRateLimit)
			{
				Range = new Range<float>(MIN_FRAME_RATE, MAX_FRAME_RATE)
			};
			vSync = new Setting<bool>(ApplyVSync);
		}

		private static void ApplyQuality(Quality value)
		{
			QualitySettings.SetQualityLevel((int)value);
		}

		// Both full-screen choices use the borderless full-screen window (original behaviour).
		private static void ApplyFullScreenMode(FullScreenMode value)
		{
			switch (value)
			{
				case FullScreenMode.WINDOWED:
					Screen.fullScreenMode = UnityEngine.FullScreenMode.Windowed;
					return;
				case FullScreenMode.BORDERLESS:
				case FullScreenMode.EXCLUSIVE:
					Screen.fullScreenMode = UnityEngine.FullScreenMode.FullScreenWindow;
					return;
				default:
					throw new ArgumentOutOfRangeException(nameof(value), value, null);
			}
		}

		private static void ApplyScreenResolution(ScreenResolution value)
		{
			Screen.SetResolution(value.width, value.height, Screen.fullScreenMode);
		}

		private static void ApplyFrameRateLimit(float value)
		{
			Application.targetFrameRate = (int)value;
		}

		private static void ApplyVSync(bool value)
		{
			QualitySettings.vSyncCount = value ? 1 : 0;
		}
	}
}
