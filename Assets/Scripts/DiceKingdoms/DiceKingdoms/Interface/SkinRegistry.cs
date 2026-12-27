using System;
using System.Collections.Generic;
using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Interface
{
	/// <summary>Maps (prefab, biome, civilization, variant) to a reskinned prefab; unknown keys fall back to the prefab itself.</summary>
	[CreateAssetMenu(fileName = "SkinRegistry", menuName = "Dice-Kingdoms/SkinRegistry", order = 0)]
	public class SkinRegistry : ScriptableObject
	{
		[Serializable]
		private struct SkinEntry
		{
			public Key key;

			public GameObject value;

			public SkinEntry(Key key, GameObject value)
			{
				this.key = key;
				this.value = value;
			}
		}

		[Serializable]
		private struct Key : IEquatable<Key>
		{
			public GameObject original;

			public Opt<Biome> biome;

			public Opt<Civilization> civilization;

			public string variant;

			public Key(GameObject original, Opt<Biome> biome, Opt<Civilization> civilization, string variant)
			{
				this.original = original;
				this.biome = biome;
				this.civilization = civilization;
				this.variant = variant;
			}

			public bool Equals(Key other)
			{
				return original == other.original && biome == other.biome && civilization == other.civilization
					&& variant == other.variant;
			}

			public override bool Equals(object obj)
			{
				return obj is Key other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(original, biome, civilization, variant);
			}

			public static bool operator ==(Key left, Key right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(Key left, Key right)
			{
				return !left.Equals(right);
			}

			public override string ToString()
			{
				return string.Format("{0} - {1} - {2} - {3}", original.name, biome, civilization, variant);
			}
		}

		[SerializeField]
		private DefaultPrefabs defaultPrefabs;

		[SerializeField]
		private List<SkinEntry> entries;

		private Dictionary<Key, GameObject> skinVariantsByKey;

		public DefaultPrefabs DefaultPrefabs => defaultPrefabs;

		protected void Awake()
		{
			OnValidate();
		}

		// Original: entries.ToDictionary(key, value) (throws on duplicate keys, as here).
		protected void OnValidate()
		{
			Dictionary<Key, GameObject> map = new Dictionary<Key, GameObject>(entries?.Count ?? 0);
			if (entries != null)
			{
				for (int i = 0; i < entries.Count; i++)
				{
					map.Add(entries[i].key, entries[i].value);
				}
			}
			skinVariantsByKey = map;
		}

		public GameObject GetSkinVariant(GameObject original, Biome? biome = null, Civilization? civilization = null, string variant = "")
		{
			// Rebuild: also builds the map lazily when the asset's Awake did not run (editor without domain reload).
			if (skinVariantsByKey == null)
			{
				OnValidate();
			}
			Key key = new Key(original, biome, civilization, variant);
			return skinVariantsByKey.TryGetValue(key, out GameObject skin) ? skin : original;
		}

		public T GetSkinVariant<T>(T original, Biome? biome = null, Civilization? civilization = null, string variant = "") where T : Component
		{
			GameObject skin = GetSkinVariant(original.gameObject, biome, civilization, variant);
			return skin == null ? null : skin.GetComponent<T>();
		}
	}
}
