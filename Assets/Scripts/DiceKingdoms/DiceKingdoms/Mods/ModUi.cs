using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>Small shared pieces of the built-in mods' match windows (Upkeep, Casino, Revive).</summary>
	public static class ModUi
	{
		private static Disasters disasters;

		/// <summary>The game's disaster list asset (its icons are the mods' face / button icons).</summary>
		public static Disasters Disasters
		{
			get
			{
				if (disasters == null)
				{
					Disasters[] found = Resources.FindObjectsOfTypeAll<Disasters>();
					disasters = found.Length > 0 ? found[0] : null;
				}
				return disasters;
			}
		}

		private static ResourceIcons resourceIcons;

		/// <summary>
		/// The game's icon of a resource (the mods' top-bar buttons use them by sprite name: Upkeep "food", Casino "gold", Revive "culture"): the
		/// game's ResourceIcons asset once the HUD has loaded it, else the sprite of that name in Resources.
		/// </summary>
		public static Sprite ResourceIcon(Resource resource, string spriteName)
		{
			if (resourceIcons == null)
			{
				ResourceIcons[] found = Resources.FindObjectsOfTypeAll<ResourceIcons>();
				resourceIcons = found.Length > 0 ? found[0] : null;
			}
			Sprite s = null;
			try { s = resourceIcons != null ? resourceIcons[resource] : null; }
			catch (IndexOutOfRangeException) { s = null; }
			return s != null ? s : Resources.Load<Sprite>(spriteName);
		}

		/// <summary>The lobby settings panel (narrow rows) for compact windows, when the scene has it.</summary>
		public static SettingSetInterface NarrowTemplate()
		{
			StartGame start = UnityEngine.Object.FindFirstObjectByType<StartGame>(FindObjectsInactive.Include);
			return start != null ? start.LobbySettingsPanel : null;
		}

		/// <summary>A tick row bound to a local value: <paramref name="set"/> gets every click; <paramref name="refresh"/> puts the tick back on <paramref name="get"/>.</summary>
		public static AbstractSettingInterface Toggle(SettingSetInterface panel, string title, Func<bool> get, Action<bool> set, out Action refresh,
			bool tickFirst = false)
		{
			refresh = null;
			if (!panel.TryGetPrefab(typeof(bool), out AbstractSettingInterface prefab)) return null;
			SettingSet.Setting<bool> proxy = new SettingSet.Setting<bool>();
			proxy.Value = get();
			AbstractSettingInterface widget = ModRows.Entry(panel, title).InstantiateContent(prefab);
			if (tickFirst) ModRows.TickFirst(widget);
			widget.BindSetting(proxy);
			bool syncing = false;
			proxy.OnValueChanged += v =>
			{
				if (syncing) return;
				set(v);
			};
			refresh = () =>
			{
				bool v = get();
				if (proxy.Value == v) return;
				syncing = true;
				proxy.Value = v;
				syncing = false;
			};
			return widget;
		}

		/// <summary>The coloured name of a player for a window text (TextMeshPro rich text).</summary>
		public static string NameOf(Player player)
		{
			if (player == null) return "?";
			return "<color=#" + ColorUtility.ToHtmlStringRGB(player.Color.Color) + ">" + player.UserName + "</color>";
		}

		/// <summary>Adds <paramref name="handler"/> to an event now and removes it when the window closes.</summary>
		public static void Bind(ModWindow w, Action add, Action remove)
		{
			add();
			w.Unbind.Add(remove);
		}
	}
}
