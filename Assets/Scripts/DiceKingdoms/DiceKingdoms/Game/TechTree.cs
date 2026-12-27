using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(menuName = "Dice-Kingdoms/TechTree")]
	public class TechTree : ScriptableObject
	{
		[Serializable]
		public struct Slot
		{
			[Serializable]
			public struct Link
			{
				public TechnologyName toTechnology;

				public int toSlot;

				public int fromPort;

				public int toPort;
			}

			[HideInInspector]
			public string name;

			public TechnologyName technology;

			public int2 position;

			public Link[] links;
		}

		[SerializeField]
		[Header("References")]
		private Technologies technologies;

		[SerializeField]
		[Header("Parameters")]
		private Civilization civilization;

		[SerializeField]
		private Slot[] slots;

		private Dictionary<Technology, Technology[]> dependencies = new Dictionary<Technology, Technology[]>();

		public Civilization Civilization => civilization;

		public Slot[] Slots => slots;

		// Built-in mods (CivJapan): a copy of a built-in tree gets its own layout; the dependency cache follows the new links.
		public void SetSlots(Slot[] value)
		{
			slots = value;
			dependencies.Clear();
		}

		// The cache depends on the slots.
		private void OnValidate()
		{
			dependencies.Clear();
		}

		// Technologies of the slots that link to this technology's slot (cached per technology).
		public Technology[] GetDependencies(Technology technology)
		{
			if (!dependencies.TryGetValue(technology, out Technology[] result))
			{
				List<Technology> found = new List<Technology>();
				for (int i = 0; i < slots.Length; i++)
				{
					Slot.Link[] links = slots[i].links;
					for (int k = 0; k < links.Length; k++)
					{
						if (slots[links[k].toSlot].technology == technology.name)
						{
							found.Add(technologies.Get(slots[i].technology));
							break;
						}
					}
				}
				result = found.ToArray();
				dependencies[technology] = result;
			}
			return result;
		}
	}
}
