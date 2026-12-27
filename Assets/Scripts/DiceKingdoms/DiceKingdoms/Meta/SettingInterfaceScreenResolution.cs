using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>Dropdown of the monitor's distinct resolutions, largest first, labelled "W × H".</summary>
	public class SettingInterfaceScreenResolution : SettingInterfaceDropdown<VideoSettings.ScreenResolution>
	{
		private static readonly System.Comparison<VideoSettings.ScreenResolution> byWidthThenHeight = CompareResolutions;

		protected override IEnumerable<(StructuredText, VideoSettings.ScreenResolution)> Values()
		{
			Resolution[] resolutions = Screen.resolutions;
			List<VideoSettings.ScreenResolution> sizes = new List<VideoSettings.ScreenResolution>(resolutions.Length);
			for (int i = 0; i < resolutions.Length; i++)
				sizes.Add(new VideoSettings.ScreenResolution { width = resolutions[i].width, height = resolutions[i].height });
			sizes.Sort(byWidthThenHeight);

			// Descending, duplicates (other refresh rates) dropped.
			List<(StructuredText, VideoSettings.ScreenResolution)> entries = new List<(StructuredText, VideoSettings.ScreenResolution)>(sizes.Count);
			for (int i = sizes.Count - 1; i >= 0; i--)
			{
				VideoSettings.ScreenResolution size = sizes[i];
				if (i < sizes.Count - 1 && CompareResolutions(size, sizes[i + 1]) == 0)
					continue;
				entries.Add((new StructuredText($"{string.Format("{0} × {1}", size.width, size.height)}"), size));
			}
			return entries;
		}

		// Same order as ScreenResolution.CompareTo in the original (width, then height).
		private static int CompareResolutions(VideoSettings.ScreenResolution a, VideoSettings.ScreenResolution b)
		{
			int byWidth = a.width.CompareTo(b.width);
			return byWidth != 0 ? byWidth : a.height.CompareTo(b.height);
		}
	}
}
