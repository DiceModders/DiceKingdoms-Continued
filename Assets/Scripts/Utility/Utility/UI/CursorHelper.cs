using System.Collections.Generic;

namespace Utility.UI
{
	/// <summary>
	/// Cursor override stack ordered by priority (highest first, equal priorities in start order).
	/// The top override's cursor is shown; with none, the default variation.
	/// </summary>
	public static class CursorHelper
	{
		public readonly struct Override
		{
			public CursorVariation Variation { get; }

			public long Token { get; }

			public Override(CursorVariation variation, long token)
			{
				Variation = variation;
				Token = token;
			}
		}

		private static List<(float priority, Override @override)> overrides = new List<(float priority, Override @override)>();

		private static long nextToken;

		private static CursorVariation defaultVariation;

		public static CursorVariation DefaultVariation
		{
			get
			{
				return defaultVariation;
			}
			set
			{
				defaultVariation = value;
				if (overrides.Count == 0)
					Use(value);
			}
		}

		public static Override StartOverride(CursorVariation variation, float priority = 0f)
		{
			Override @override = new Override(variation, nextToken++);
			// Stable insert, same order as the original's sort.
			int index = 0;
			while (index < overrides.Count && overrides[index].priority >= priority)
				index++;
			overrides.Insert(index, (priority, @override));
			if (index == 0)
				Use(variation);
			return @override;
		}

		public static void EndOverride(Override @override)
		{
			for (int i = 0; i < overrides.Count; i++)
			{
				if (overrides[i].@override.Token != @override.Token)
					continue;
				overrides.RemoveAt(i);
				if (i == 0)
					Use(overrides.Count > 0 ? overrides[0].@override.Variation : defaultVariation);
				return;
			}
		}

		// A missing variation shows the default cursor (the original threw or fell back to the system cursor).
		private static void Use(CursorVariation variation)
		{
			if (variation == null)
				variation = defaultVariation;
			if (variation != null)
				variation.Use();
			else
				UnityEngine.Cursor.SetCursor(null, UnityEngine.Vector2.zero, UnityEngine.CursorMode.Auto);
		}
	}
}
