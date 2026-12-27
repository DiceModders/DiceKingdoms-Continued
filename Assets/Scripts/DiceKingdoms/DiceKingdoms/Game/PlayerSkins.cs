using System.Collections.Generic;
using DiceKingdoms.Interface;

namespace DiceKingdoms.Game
{
	public class PlayerSkins
	{
		private Civilization civilization;

		// Rebuild (built-in mods): the built-in civilization whose biome and models are used. Equal to civilization for 0..4;
		// for a mod civilization (5..127) its look-alike (ModCore built the skins for the look-alike, then stored the real number).
		private Civilization looks;

		private SkinRegistry skinRegistry;

		private Biome biome;

		private readonly Dictionary<BuildingType, BuildingVisual> buildingVisualCache = new Dictionary<BuildingType, BuildingVisual>();

		private readonly Dictionary<NatureTile, NatureVisualHub> natureVisualCache = new Dictionary<NatureTile, NatureVisualHub>();

		private readonly Dictionary<InnerCliff.Key, InnerCliffVisualHub> innerCliffVisualCache = new Dictionary<InnerCliff.Key, InnerCliffVisualHub>();

		private readonly Dictionary<Unit.Type, UnitVisual> unitVisualCache = new Dictionary<Unit.Type, UnitVisual>();

		private ShipVisual shipVisualCache;

		// Setting it also selects the biome (1:1 by value) and clears the visual caches (ship cache is kept, as in the original).
		public Civilization Civilization
		{
			get
			{
				return civilization;
			}
			set
			{
				civilization = value;
				looks = value;
				biome = value switch
				{
					Civilization.EUROPE => Biome.PLAINS,
					Civilization.MIDDLE_EAST => Biome.DESERT,
					Civilization.VIKING => Biome.SNOW,
					Civilization.ANCIENT => Biome.MEDITERRANEAN,
					Civilization.MAYA => Biome.JUNGLE,
					_ => throw new System.ArgumentOutOfRangeException("civilization", value, null)
				};
				buildingVisualCache.Clear();
				natureVisualCache.Clear();
				innerCliffVisualCache.Clear();
				unitVisualCache.Clear();
			}
		}

		public Biome Biome => biome;

		public PlayerSkins(Civilization civilization, SkinRegistry skinRegistry)
		{
			Civilization = civilization;
			this.skinRegistry = skinRegistry;
		}

		/// <summary>The built-in civilization the looks come from (itself for 0..4).</summary>
		public Civilization Looks => looks;

		/// <summary>A mod civilization: built for its look-alike (biome, models), then the real number is stored.</summary>
		public static PlayerSkins ForModCivilization(Civilization civilization, Civilization looksLike, SkinRegistry skinRegistry)
		{
			PlayerSkins skins = new PlayerSkins(looksLike, skinRegistry);
			skins.civilization = civilization;
			return skins;
		}

		public PlayerSkins Clone()
		{
			return civilization == looks
				? new PlayerSkins(civilization, skinRegistry)
				: ForModCivilization(civilization, looks, skinRegistry);
		}

		// Buildings, units and ships are skinned by civilization; nature and inner cliffs by biome.
		public BuildingVisual GetBuildingVisualPrefab(BuildingType buildingType)
		{
			CheckModLooks();
			if (!buildingVisualCache.TryGetValue(buildingType, out BuildingVisual visual))
			{
				// Built-in mods: the Casino per civilization, Japan's / the Europe reskin's copies, else the game's skin.
				visual = DiceKingdoms.Mods.CasinoType.Is(buildingType)
					? DiceKingdoms.Mods.ModSkins.FindCasino(buildingType.visualPrefab, civilization, looks)
					: DiceKingdoms.Mods.ModSkins.Find(buildingType.visualPrefab, civilization);
				if (visual == null) visual = skinRegistry.GetSkinVariant(buildingType.visualPrefab, null, looks);
				buildingVisualCache[buildingType] = visual;
			}
			return visual;
		}

		public NatureVisualHub GetNatureVisualHubPrefab(NatureTile natureTile)
		{
			if (!natureVisualCache.TryGetValue(natureTile, out NatureVisualHub visual))
			{
				visual = skinRegistry.GetSkinVariant(skinRegistry.DefaultPrefabs.Nature(natureTile), biome);
				natureVisualCache[natureTile] = visual;
			}
			return visual;
		}

		public InnerCliffVisualHub GetInnerCliffVisualHubPrefab(InnerCliff.Key innerCliffKey)
		{
			if (!innerCliffVisualCache.TryGetValue(innerCliffKey, out InnerCliffVisualHub visual))
			{
				visual = skinRegistry.GetSkinVariant(skinRegistry.DefaultPrefabs.InnerCliff(innerCliffKey), biome);
				innerCliffVisualCache[innerCliffKey] = visual;
			}
			return visual;
		}

		public UnitVisual GetUnitVisualPrefab(Unit.Type unitType)
		{
			CheckModLooks();
			if (!unitVisualCache.TryGetValue(unitType, out UnitVisual visual))
			{
				UnitVisual original = skinRegistry.DefaultPrefabs.Unit(unitType);
				visual = DiceKingdoms.Mods.ModSkins.Find(original, civilization);
				if (visual == null) visual = skinRegistry.GetSkinVariant(original, null, looks);
				unitVisualCache[unitType] = visual;
			}
			return visual;
		}

		public ShipVisual GetShipVisualPrefab()
		{
			CheckModLooks();
			if (shipVisualCache == null)
			{
				ShipVisual original = skinRegistry.DefaultPrefabs.Ship;
				shipVisualCache = DiceKingdoms.Mods.ModSkins.Find(original, civilization);
				if (shipVisualCache == null) shipVisualCache = skinRegistry.GetSkinVariant(original, null, looks);
			}
			return shipVisualCache;
		}

		// Built-in mods: the Europe reskin's switch changes which prefabs a Europe player gets (looks only, local).
		private bool modReskin;

		private void CheckModLooks()
		{
			if (civilization != Civilization.EUROPE)
			{
				return;
			}
			bool now = DiceKingdoms.Mods.ModSkins.ReskinOn;
			if (now == modReskin)
			{
				return;
			}
			modReskin = now;
			buildingVisualCache.Clear();
			unitVisualCache.Clear();
			shipVisualCache = null;
		}
	}
}
