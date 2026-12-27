using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The built-in features' texts: each mod's own <c>texts.json</c> (copied unchanged into <c>Assets/Resources/BuiltInMods/&lt;name&gt;.texts.json</c>,
	/// the mods embedded it as LogicalName texts.json) registered with <see cref="ModTexts"/> under the mod's identity, so rule titles
	/// (<c>rule.&lt;key&gt;.title</c>), group headings and the windows' texts follow the game's language exactly as with ModCore's Tx.T.
	/// </summary>
	public static class BuiltInTexts
	{
		private static readonly HashSet<string> loaded = new HashSet<string>(StringComparer.Ordinal);

		/// <summary>Loads <c>BuiltInMods/&lt;resource&gt;.texts</c> for <paramref name="owner"/> once.</summary>
		public static void Load(ModIdentity owner, string resource)
		{
			if (owner == null || !loaded.Add(owner.Id)) return;
			TextAsset asset = Resources.Load<TextAsset>("BuiltInMods/" + resource + ".texts");
			if (asset == null)
			{
				Debug.LogWarning("[Mods] texts of " + owner.Name + " are missing (Resources/BuiltInMods/" + resource + ".texts.json); English fallbacks are used.");
				return;
			}
			ModTexts.Load(owner, asset.text);
			Resources.UnloadAsset(asset);
		}

		/// <summary>The mod's text in the current language with values put in (ModCore Tx.T); the key when the mod has no such text.</summary>
		public static string T(ModIdentity owner, string key, params object[] values)
		{
			TextSet set = ModTexts.Of(owner);
			if (set == null || !set.Has(key)) return key;
			return values == null || values.Length == 0 ? set.Get(key) : set.Format(key, values);
		}
	}
}
