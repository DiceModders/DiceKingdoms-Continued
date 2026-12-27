using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in CivJapan 1.0.0 (DiceKingdoms-CivJapan\src\Plugin.cs, Civilization.cs, TechTree.cs): civilization key
	/// <c>dicemodders.japan</c> (FNV id 78 unless another key collides), looks like Viking; publishes <c>modcore.civs</c> = <c>v3dicemodders.japan@1.0.0</c>
	/// and marks CivJapan as a simulation mod (empty fingerprint). Lock-step part: its tech tree = a copy of the Viking tree with the slots, technologies
	/// and links of the mod's embedded techtree.json (Resources/BuiltInMods/japan.techtree.json, the same file); only the links decide which technology
	/// is learnable (TechTree.GetDependencies), positions / ports are the drawing. AI build orders from the mod's build_orders.txt (host-only AI).
	/// No rule, no switch in the mod (the rebuild's switch removes the civilization: then it is not published, as a player without the mod).
	/// Looks (models, pictures, ground colours, names / unit texts per language) are local only: until they are imported, Japan shows Viking's.
	/// </summary>
	public static class JapanFeature
	{
		private static ModCivilization civ;
		private static TechTree tree;
		private static bool installed;

		public static ModCivilization Civilization => civ;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			ModFeatures.CivJapan.MarkAvailable();
			ModFeatures.CivJapan.WhenOn(Add, Remove);
		}

		private static void Add()
		{
			if (civ != null) return;
			civ = KnownRules.RegisterJapan(Tree);
			// names per language and the unit / technology texts shown while the local player plays Japan (japan.json, as the mod)
			TextAsset data = Resources.Load<TextAsset>("BuiltInMods/japan");
			if (data != null)
			{
				try
				{
					if (MiniJson.Parse(data.text) is Dictionary<string, object> root)
					{
						if (root.TryGetValue("name", out object n) && n is Dictionary<string, object> names)
							civ.Rename(Strings(names));
						if (root.TryGetValue("texts", out object t) && t is Dictionary<string, object> texts)
						{
							Dictionary<string, Dictionary<string, string>> byKey = new Dictionary<string, Dictionary<string, string>>();
							foreach (KeyValuePair<string, object> kv in texts)
								if (kv.Value is Dictionary<string, object> langs) byKey[kv.Key] = Strings(langs);
							ModTexts.SetCivilizationTexts(civ.Id, byKey);
						}
					}
				}
				catch (Exception e) { Debug.LogError("[Mods] Japan: japan.json: " + e.Message); }
				Resources.UnloadAsset(data);
			}
			TextAsset orders = Resources.Load<TextAsset>("BuiltInMods/japan.build_orders");
			if (orders != null)
			{
				int n = ModCivilizations.SetBuildOrders(civ, orders.text);
				Resources.UnloadAsset(orders);
				DevLog.Info($"[Mods] Japan: civilization {civ.Id}, {n} AI build orders read");
			}
		}

		private static void Remove()
		{
			if (civ == null) return;
			ModTexts.SetCivilizationTexts(civ.Id, null);
			ModCivilizations.Remove(civ);
			civ = null;
		}

		/// <summary>The tree provider (asked on every lookup: the same instance after the first build).</summary>
		private static TechTree Tree()
		{
			if (tree != null) return tree;
			Technologies technologies = Technologies();
			if (technologies == null) return null;
			TechTree viking = technologies.TechTree(DiceKingdoms.Interface.Civilization.VIKING);
			TextAsset json = Resources.Load<TextAsset>("BuiltInMods/japan.techtree");
			if (viking == null || json == null) return null;
			TechTree copy = UnityEngine.Object.Instantiate(viking);
			copy.name = viking.name + " (Japan)";
			copy.hideFlags = HideFlags.DontUnloadUnusedAsset;
			TechTree.Slot[] slots = Layout(json.text, copy.Slots);
			Resources.UnloadAsset(json);
			if (slots == null) return null;
			copy.SetSlots(slots);
			DevLog.Info($"[Mods] Japan: tech tree written into '{copy.name}' ({slots.Length} slots)");
			return tree = copy;
		}

		private static Technologies Technologies()
		{
			Technologies[] found = Resources.FindObjectsOfTypeAll<Technologies>();
			return found.Length > 0 ? found[0] : null;
		}

		private sealed class SlotData
		{
			public string Name;
			public TechnologyName Tech;
			public int X, Y;
			public readonly List<TechTree.Slot.Link> Links = new List<TechTree.Slot.Link>();
		}

		/// <summary>
		/// JapanTree.Read + Write of the mod: slots in "slot" order (no gaps), links from "unlocks"; a box with several lines on one side spreads them
		/// by direction (fromPort = sign(dy) when the box has more than one outgoing line, toPort = -sign(dy) with more than one incoming).
		/// The copy keeps its own slot count where the file differs (the first n are written), as the mod.
		/// </summary>
		public static TechTree.Slot[] Layout(string json, TechTree.Slot[] existing)
		{
			if (!(MiniJson.Parse(json) is Dictionary<string, object> root)) return null;
			List<object> slotsEl = null;
			foreach (KeyValuePair<string, object> civ in root)
			{
				if (civ.Value is Dictionary<string, object> o && o.TryGetValue("slots", out object s) && s is List<object> list)
				{
					slotsEl = list;
					break;
				}
			}
			if (slotsEl == null) return null;
			List<SlotData> data = new List<SlotData>();
			List<string[]> unlocks = new List<string[]>();
			foreach (object item in slotsEl)
			{
				Dictionary<string, object> el = (Dictionary<string, object>)item;
				string tech = (string)el["technology"];
				List<object> pos = (List<object>)el["position"];
				SlotData d = new SlotData { Name = tech, Tech = (TechnologyName)Enum.Parse(typeof(TechnologyName), tech), X = ToInt(pos[0]), Y = ToInt(pos[1]) };
				List<string> u = new List<string>();
				if (el.TryGetValue("unlocks", out object ul) && ul is List<object> ulist)
					foreach (object x in ulist) u.Add((string)x);
				int idx = el.TryGetValue("slot", out object se) ? ToInt(se) : data.Count;
				while (data.Count <= idx)
				{
					data.Add(null);
					unlocks.Add(null);
				}
				data[idx] = d;
				unlocks[idx] = u.ToArray();
			}
			if (data.Contains(null)) throw new InvalidOperationException("slot numbers have gaps");
			Dictionary<string, int> slotOf = new Dictionary<string, int>();
			for (int i = 0; i < data.Count; i++) slotOf[data[i].Name] = i;
			int[] outCount = new int[data.Count], inCount = new int[data.Count];
			for (int i = 0; i < data.Count; i++)
				foreach (string u in unlocks[i])
				{
					if (slotOf.TryGetValue(u, out int j))
					{
						outCount[i]++;
						inCount[j]++;
					}
					else Debug.LogWarning("[Mods] Japan tech tree: " + data[i].Name + " unlocks unknown " + u);
				}
			for (int i = 0; i < data.Count; i++)
				foreach (string u in unlocks[i])
				{
					if (!slotOf.TryGetValue(u, out int j)) continue;
					int dy = Math.Sign(data[j].Y - data[i].Y);
					data[i].Links.Add(new TechTree.Slot.Link { toTechnology = data[j].Tech, toSlot = j, fromPort = outCount[i] > 1 ? dy : 0, toPort = inCount[j] > 1 ? -dy : 0 });
				}
			TechTree.Slot[] slots = (TechTree.Slot[])existing.Clone();
			if (slots.Length != data.Count) Debug.LogWarning($"[Mods] Japan tech tree: the file has {data.Count} slots, the game {slots.Length}");
			int n = Math.Min(slots.Length, data.Count);
			for (int i = 0; i < n; i++)
			{
				TechTree.Slot s = slots[i];
				SlotData d = data[i];
				s.name = d.Name;
				s.technology = d.Tech;
				s.position = new int2(d.X, d.Y);
				s.links = d.Links.ToArray();
				slots[i] = s;
			}
			return slots;
		}

		private static Dictionary<string, string> Strings(Dictionary<string, object> map)
		{
			Dictionary<string, string> result = new Dictionary<string, string>(map.Count);
			foreach (KeyValuePair<string, object> kv in map)
				if (kv.Value is string s) result[kv.Key] = s;
			return result;
		}

		private static int ToInt(object o) => Convert.ToInt32(o, System.Globalization.CultureInfo.InvariantCulture);
	}
}
