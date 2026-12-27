using System;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.U2D;

namespace DiceKingdoms.Meta
{
	public class IconRenderer : MonoBehaviour
	{
		private readonly struct AtlasKey : IEquatable<AtlasKey>
		{
			public enum Type
			{
				BUILDINGS = 0,
				UNITS = 1,
				DICE = 2
			}

			public readonly Type type;

			public readonly Civilization civilization;

			public static AtlasKey[] VALUES = new AtlasKey[]
			{
				new AtlasKey(Type.BUILDINGS, Civilization.EUROPE),
				new AtlasKey(Type.UNITS, Civilization.EUROPE),
				new AtlasKey(Type.BUILDINGS, Civilization.MIDDLE_EAST),
				new AtlasKey(Type.UNITS, Civilization.MIDDLE_EAST),
				new AtlasKey(Type.BUILDINGS, Civilization.VIKING),
				new AtlasKey(Type.UNITS, Civilization.VIKING),
				new AtlasKey(Type.BUILDINGS, Civilization.ANCIENT),
				new AtlasKey(Type.UNITS, Civilization.ANCIENT),
				new AtlasKey(Type.BUILDINGS, Civilization.MAYA),
				new AtlasKey(Type.UNITS, Civilization.MAYA),
				new AtlasKey(Type.DICE, Civilization.EUROPE)
			};

			public AtlasKey(Type type, Civilization civilization)
			{
				this.type = type;
				this.civilization = civilization;
			}

			public bool Equals(AtlasKey other)
			{
				return type == other.type && civilization == other.civilization;
			}

			public override bool Equals(object obj)
			{
				return obj is AtlasKey other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine((int)type, (int)civilization);
			}

			public static bool operator ==(AtlasKey left, AtlasKey right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(AtlasKey left, AtlasKey right)
			{
				return !left.Equals(right);
			}
		}

		[Header("References")]
		[SerializeField]
		private Camera camera;

		[SerializeField]
		private Transform subjectHolder;

		[SerializeField]
		private PlayerColors playerColors;

		[SerializeField]
		[Header("Atlases")]
		private SpriteAtlas atlasDice;

		[SerializeField]
		private SpriteAtlas atlasBuildingsEurope;

		[SerializeField]
		private SpriteAtlas atlasUnitsEurope;

		[SerializeField]
		private SpriteAtlas atlasBuildingsMiddleEast;

		[SerializeField]
		private SpriteAtlas atlasUnitsMiddleEast;

		[SerializeField]
		private SpriteAtlas atlasBuildingsViking;

		[SerializeField]
		private SpriteAtlas atlasUnitsViking;

		[SerializeField]
		private SpriteAtlas atlasBuildingsAncient;

		[SerializeField]
		private SpriteAtlas atlasUnitsAncient;

		[SerializeField]
		private SpriteAtlas atlasBuildingsMaya;

		[SerializeField]
		private SpriteAtlas atlasUnitsMaya;

		[Header("Constants")]
		[SerializeField]
		private float distanceFactor;

		[SerializeField]
		private float translationAdjustment;

		[SerializeField]
		private float zoomAdjustment;

		[SerializeField]
		private float marginRatio;

		[SerializeField]
		private int iterations;

		[SerializeField]
		private int adjustSize;

		[SerializeField]
		private int renderSize;

		[SerializeField]
		private int renderMultiSample;

		[SerializeField]
		[Header("Data")]
		private string buildingIconsFolder;

		[SerializeField]
		private string nameFilter;

		[SerializeField]
		[Header("Test")]
		private Transform testPrefab;

		[SerializeField]
		private string testFolder;

		// Only member of the original icon baker left in the player build: the bake itself (render each building /
		// unit / dice prefab per player colour into buildingIconsFolder and pack the atlases) was editor-only and
		// stripped. The game shows the baked sprites through BuildingVisual.icons / UnitVisual.icons / Dice.icon.
		private SpriteAtlas GetAtlas(AtlasKey key)
		{
			switch (key.type)
			{
				case AtlasKey.Type.BUILDINGS:
					switch (key.civilization)
					{
						case Civilization.EUROPE: return atlasBuildingsEurope;
						case Civilization.MIDDLE_EAST: return atlasBuildingsMiddleEast;
						case Civilization.VIKING: return atlasBuildingsViking;
						case Civilization.ANCIENT: return atlasBuildingsAncient;
						case Civilization.MAYA: return atlasBuildingsMaya;
					}
					break;
				case AtlasKey.Type.UNITS:
					switch (key.civilization)
					{
						case Civilization.EUROPE: return atlasUnitsEurope;
						case Civilization.MIDDLE_EAST: return atlasUnitsMiddleEast;
						case Civilization.VIKING: return atlasUnitsViking;
						case Civilization.ANCIENT: return atlasUnitsAncient;
						case Civilization.MAYA: return atlasUnitsMaya;
					}
					break;
				case AtlasKey.Type.DICE:
					return atlasDice;
			}
			throw new ArgumentOutOfRangeException();
		}
	}
}
