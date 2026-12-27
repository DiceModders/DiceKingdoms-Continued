using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>Default (unskinned) prefabs for units, nature tiles, inner cliffs and ships.</summary>
	[CreateAssetMenu(fileName = "DefaultPrefabs", menuName = "Dice-Kingdoms/DefaultPrefabs", order = 0)]
	public class DefaultPrefabs : ScriptableObject
	{
		[SerializeField]
		private UnitVisual[] unitVisualPrefabs;

		[SerializeField]
		private NatureVisualHub[] natureVisualPrefabs;

		[SerializeField]
		private InnerCliffVisualHub[] innerCliffVisualPrefabs;

		[SerializeField]
		private ShipVisual shipVisualPrefab;

		private Dictionary<Unit.Type, UnitVisual> unitVisualPrefabsByType;

		private Dictionary<NatureTile, NatureVisualHub> natureVisualPrefabsByTile;

		private Dictionary<InnerCliff.Key, InnerCliffVisualHub> innerCliffVisualPrefabsByKey;

		// Distinct keys in prefab order (original: Select(key).Distinct()).
		public IEnumerable<InnerCliff.Key> InnerCliffKeys
		{
			get
			{
				List<InnerCliff.Key> keys = new List<InnerCliff.Key>(innerCliffVisualPrefabs.Length);
				for (int i = 0; i < innerCliffVisualPrefabs.Length; i++)
				{
					InnerCliff.Key key = innerCliffVisualPrefabs[i].key;
					if (!keys.Contains(key))
					{
						keys.Add(key);
					}
				}
				return keys;
			}
		}

		public ShipVisual Ship => shipVisualPrefab;

		public UnitVisual Unit(Unit.Type unitType)
		{
			EnsureMaps();
			return unitVisualPrefabsByType[unitType];
		}

		public NatureVisualHub Nature(NatureTile natureTile)
		{
			EnsureMaps();
			return natureVisualPrefabsByTile[natureTile];
		}

		public InnerCliffVisualHub InnerCliff(InnerCliff.Key innerCliffKey)
		{
			EnsureMaps();
			return innerCliffVisualPrefabsByKey[innerCliffKey];
		}

		protected void Awake()
		{
			OnValidate();
		}

		// Original: three ToDictionary calls (throw on duplicate keys, as here).
		protected void OnValidate()
		{
			if (unitVisualPrefabs == null || natureVisualPrefabs == null || innerCliffVisualPrefabs == null)
			{
				return;
			}
			Dictionary<Unit.Type, UnitVisual> units = new Dictionary<Unit.Type, UnitVisual>(unitVisualPrefabs.Length);
			foreach (UnitVisual visual in unitVisualPrefabs)
			{
				units.Add(visual.unitType, visual);
			}
			Dictionary<NatureTile, NatureVisualHub> nature = new Dictionary<NatureTile, NatureVisualHub>(natureVisualPrefabs.Length);
			foreach (NatureVisualHub visual in natureVisualPrefabs)
			{
				nature.Add(visual.natureTile, visual);
			}
			Dictionary<InnerCliff.Key, InnerCliffVisualHub> cliffs = new Dictionary<InnerCliff.Key, InnerCliffVisualHub>(innerCliffVisualPrefabs.Length);
			foreach (InnerCliffVisualHub visual in innerCliffVisualPrefabs)
			{
				cliffs.Add(visual.key, visual);
			}
			unitVisualPrefabsByType = units;
			natureVisualPrefabsByTile = nature;
			innerCliffVisualPrefabsByKey = cliffs;
		}

		// Rebuild: lazy build when the asset's Awake did not run (editor without domain reload).
		private void EnsureMaps()
		{
			if (unitVisualPrefabsByType == null)
			{
				OnValidate();
			}
		}
	}
}
