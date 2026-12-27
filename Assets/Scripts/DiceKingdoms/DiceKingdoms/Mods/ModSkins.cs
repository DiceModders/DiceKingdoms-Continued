using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The built-in mods' looks (CivJapan, EuropeReskin, Casino per civilization): prefab copies made ONCE in the editor by
	/// <c>DKRebuild.Editor.BuiltInLooksImporter</c> from the mods' .dkmesh models (Assets/Resources/BuiltInMods/Looks), listed in this asset
	/// (Resources/BuiltInMods/ModSkins). PlayerSkins asks here before the game's SkinRegistry, keyed like it: (the game's default prefab,
	/// civilization, variant). Variants: "" = a mod civilization's own copy (Japan 78), "reskin" = EuropeReskin (only while its switch is on),
	/// "casino" = the Casino of that civilization ("casino-reskin" for the reskinned Europe). Looks only: nothing here touches the simulation.
	/// The copies are listed by Resources path and loaded on their first use, so a match loads only the copies its players need.
	/// </summary>
	[CreateAssetMenu(fileName = "ModSkins", menuName = "Dice-Kingdoms/ModSkins (built-in mods)", order = 1)]
	public class ModSkins : ScriptableObject
	{
		[Serializable]
		public struct Entry
		{
			public GameObject original;
			public int civilization;
			public string variant;
			/// <summary>Resources path of the copy ("BuiltInMods/Looks/Japan/Prefabs/House Viking").</summary>
			public string skin;
		}

		public const string Reskin = "reskin";
		public const string Casino = "casino";
		public const string CasinoReskin = "casino-reskin";

		public List<Entry> entries = new List<Entry>();

		/// <summary>Island colours of a civilization (ModCore IslandColours): a recoloured copy of a palette, per set g (ground) / n (nature) / h (hills).</summary>
		[Serializable]
		public struct Palette
		{
			public int civilization;
			public string set;
			public Texture source;
			public Texture2D copy;
		}

		public List<Palette> palettes = new List<Palette>();

		/// <summary>Resources path of the pictures inside texts of CivJapan ("building-icon-house-japan-red", ...) and of the Casino
		/// ("org.dicemodders.dicekingdoms.casino casino-europe 0", ...) as the mods add them with ModCore TextSprites; made by the editor icon baker.</summary>
		public string textSprites;

		private static bool textAdded;

		/// <summary>Adds the <see cref="textSprites"/> sheet to the default sprite asset's fallbacks once, so texts find Japan's pictures by name
		/// (other names are untouched).</summary>
		public static void AddTextSprites()
		{
			ModSkins s = Instance;
			TMPro.TMP_SpriteAsset root = TMPro.TMP_Settings.defaultSpriteAsset;
			if (s == null || string.IsNullOrEmpty(s.textSprites) || root == null) return;
			TMPro.TMP_SpriteAsset sheet = Resources.Load<TMPro.TMP_SpriteAsset>(s.textSprites);
			if (sheet == null) return;
			root.fallbackSpriteAssets ??= new List<TMPro.TMP_SpriteAsset>();
			if (!root.fallbackSpriteAssets.Contains(sheet)) root.fallbackSpriteAssets.Add(sheet);
		}

		private Dictionary<(int, string, int), Texture2D> paletteMap;

		/// <summary>The recoloured palette for <paramref name="source"/> on an island of <paramref name="civilization"/>, or null.</summary>
		public static Texture2D PaletteFor(int civilization, string set, Texture source)
		{
			ModSkins s = Instance;
			if (s == null || source == null || s.palettes.Count == 0) return null;
			if (s.paletteMap == null)
			{
				s.paletteMap = new Dictionary<(int, string, int), Texture2D>(s.palettes.Count);
				foreach (Palette p in s.palettes)
					if (p.source != null && p.copy != null) s.paletteMap[(p.civilization, p.set, p.source.GetInstanceID())] = p.copy;
			}
			return s.paletteMap.TryGetValue((civilization, set, source.GetInstanceID()), out Texture2D t) ? t : null;
		}

		public static bool HasPalettes(int civilization)
		{
			ModSkins s = Instance;
			if (s == null) return false;
			foreach (Palette p in s.palettes)
				if (p.civilization == civilization) return true;
			return false;
		}

		private static ModSkins instance;
		private static bool loaded;
		private Dictionary<(int, int, string), string> map;
		private readonly Dictionary<string, GameObject> loadedSkins = new Dictionary<string, GameObject>();

		public static ModSkins Instance
		{
			get
			{
				if (!loaded)
				{
					loaded = true;
					instance = Resources.Load<ModSkins>("BuiltInMods/ModSkins");
				}
				return instance;
			}
		}

		private GameObject Get(GameObject original, int civilization, string variant)
		{
			if (original == null) return null;
			if (map == null)
			{
				map = new Dictionary<(int, int, string), string>(entries.Count);
				for (int i = 0; i < entries.Count; i++)
				{
					Entry e = entries[i];
					if (e.original != null && !string.IsNullOrEmpty(e.skin)) map[(e.original.GetInstanceID(), e.civilization, e.variant ?? string.Empty)] = e.skin;
				}
			}
			if (!map.TryGetValue((original.GetInstanceID(), civilization, variant ?? string.Empty), out string path)) return null;
			if (!loadedSkins.TryGetValue(path, out GameObject skin))
			{
				skin = Resources.Load<GameObject>(path);   // first use only (PlayerSkins caches the result per player)
				if (skin == null) Debug.LogError("[Mods] look copy missing: " + path);
				loadedSkins[path] = skin;
			}
			return skin;
		}

		/// <summary>EuropeReskin's switch (local, looks only; read when a player's skins look a prefab up).</summary>
		public static bool ReskinOn => ModFeatures.EuropeReskin.Available && ModFeatures.EuropeReskin.IsOn;

		/// <summary>The built-in mods' variant of <paramref name="original"/> for a player of <paramref name="civilization"/>, or null (then the game's).</summary>
		public static T Find<T>(T original, Civilization civilization) where T : Component
		{
			ModSkins s = Instance;
			if (s == null || original == null) return null;
			GameObject skin = null;
			int civ = (int)civilization;
			if (civ > 4)
			{
				if (!textAdded) { textAdded = true; AddTextSprites(); }   // the first player of a mod civilization: its pictures inside texts
				skin = s.Get(original.gameObject, civ, string.Empty);
			}
			else if (civilization == Civilization.EUROPE && ReskinOn) skin = s.Get(original.gameObject, 0, Reskin);
			return skin != null ? skin.GetComponent<T>() : null;
		}

		/// <summary>The Casino's look for a player of <paramref name="civilization"/> (borrowing <paramref name="looks"/>); null = the Market's (the mod's fallback).</summary>
		public static BuildingVisual FindCasino(BuildingVisual market, Civilization civilization, Civilization looks)
		{
			ModSkins s = Instance;
			if (s == null || market == null) return null;
			GameObject skin = null;
			int civ = (int)civilization;
			if (civ > 4) skin = s.Get(market.gameObject, civ, Casino);
			else if (civilization == Civilization.EUROPE && ReskinOn) skin = s.Get(market.gameObject, 0, CasinoReskin);
			if (skin == null) skin = s.Get(market.gameObject, (int)looks, Casino);
			if (skin != null && !textAdded) { textAdded = true; AddTextSprites(); }   // the Casino's pictures inside texts
			return skin != null ? skin.GetComponent<BuildingVisual>() : null;
		}
	}
}
