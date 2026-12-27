using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Settings panel for one <see cref="SettingSet"/>: per reflected setting an optional header and an entry row
	/// holding the widget registered for the setting's value type. Rebuilt on enable and when the set changes
	/// while enabled.
	/// </summary>
	public class SettingSetInterface : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private AbstractSettingInterface[] settingInterfacePrefabs;

		[SerializeField]
		private SettingEntryInterface settingEntryInterfacePrefab;

		[SerializeField]
		private Label headerPrefab;

		[SerializeField]
		private RectTransform holder;

		private readonly Dictionary<Type, AbstractSettingInterface> settingInterfacePrefabsByType = new Dictionary<Type, AbstractSettingInterface>();

		private SettingSet settingSet;

		private List<AbstractSettingInterface> settingInterfaces = new List<AbstractSettingInterface>();

		public SettingSet SettingSet
		{
			get
			{
				return settingSet;
			}
			set
			{
				settingSet = value;
				if (isActiveAndEnabled)
					GenerateElements();
			}
		}

		/// <summary>Applies to the widgets generated so far (new ones start as their prefab).</summary>
		public bool Interactable
		{
			set
			{
				for (int i = 0; i < settingInterfaces.Count; i++)
					settingInterfaces[i].Interactable = value;
			}
		}

		protected void Awake()
		{
			settingInterfacePrefabsByType.Clear();
			for (int i = 0; i < settingInterfacePrefabs.Length; i++)
			{
				AbstractSettingInterface prefab = settingInterfacePrefabs[i];
				Type settingType = GetSettingType(prefab.GetType());
				if (settingType == null)
					throw new Exception(string.Format("No setting type found for {0}.", prefab.GetType()));
				if (settingInterfacePrefabsByType.TryGetValue(settingType, out AbstractSettingInterface existing))
					throw new Exception(string.Format("Duplicate setting interfaces for `{0}` ({1} and {2}).", settingType, existing, prefab));
				settingInterfacePrefabsByType[settingType] = prefab;
			}
		}

		protected void OnEnable()
		{
			if (settingSet != null)
				GenerateElements();
		}

		// T of the first SettingInterface<T> in the type's base chain.
		private static Type GetSettingType(Type type)
		{
			for (; type != null; type = type.BaseType)
			{
				if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(SettingInterface<>))
					return type.GetGenericArguments()[0];
			}
			return null;
		}

		private void GenerateElements()
		{
			while (holder.childCount > 0)
				DestroyImmediate(holder.GetChild(0).gameObject);
			settingInterfaces.Clear();

			string setName = settingSet.name;
			foreach (SettingSet.ReflectedSetting<SettingSet.ISetting> reflected in settingSet.ReflectSettings<SettingSet.ISetting>())
			{
				Type valueType = reflected.ValueType;
				if (valueType == null || !settingInterfacePrefabsByType.TryGetValue(valueType, out AbstractSettingInterface prefab))
					throw new Exception(string.Format("No setting interface known for `{0}`.", valueType));

				string headerKey = reflected.HeaderKey;
				if (headerKey != null)
				{
					Label header = Instantiate(headerPrefab, holder);
					header.SetText(new StructuredText($"{ITextElement.L("settings." + setName + ".header." + headerKey)}"));
				}

				SettingEntryInterface entry = Instantiate(settingEntryInterfacePrefab, holder);
				entry.Label = new StructuredText($"{ITextElement.L("settings." + setName + ".setting." + reflected.DisplayNameKey)}");
				AbstractSettingInterface settingInterface = entry.InstantiateContent(prefab);
				settingInterface.BindSetting(reflected.Get(settingSet));
				settingInterfaces.Add(settingInterface);
			}
			if (Generated != null)
			{
				// extra rows must never break the game's own panel
				try { Generated(this); }
				catch (Exception e) { Debug.LogException(e); }
			}
		}

		// ---- Rebuild: extra rows after the set's own (built-in mods' lobby rules and switches) ----

		/// <summary>Raised after the rows of the set were (re)built; add extra rows with <see cref="AddHeader"/> / <see cref="AddEntry"/>.</summary>
		public event Action<SettingSetInterface> Generated;

		/// <summary>Rebuilds every row now (when active), e.g. after extra rows changed.</summary>
		public void Regenerate()
		{
			if (settingSet != null && isActiveAndEnabled)
				GenerateElements();
		}

		/// <summary>The widget prefab registered for a setting value type.</summary>
		public bool TryGetPrefab(Type valueType, out AbstractSettingInterface prefab)
		{
			return settingInterfacePrefabsByType.TryGetValue(valueType, out prefab);
		}

		/// <summary>Any registered dropdown widget prefab over an enum (to be re-used for other drop-downs).</summary>
		public AbstractSettingInterface FindEnumDropdownPrefab()
		{
			foreach (KeyValuePair<Type, AbstractSettingInterface> pair in settingInterfacePrefabsByType)
				if (pair.Key.IsEnum && pair.Value != null)
					return pair.Value;
			return null;
		}

		/// <summary>Every registered widget prefab (to re-use their parts, e.g. the small button of the lobby code widget).</summary>
		public IEnumerable<AbstractSettingInterface> Prefabs => settingInterfacePrefabsByType.Values;

		/// <summary>The header prefab (title / text lines in the panel's own style).</summary>
		public Label HeaderPrefab => headerPrefab;

		/// <summary>Where the rows live (the scroll view's content).</summary>
		public RectTransform Holder => holder;

		/// <summary>Removes every row now (a panel used without a setting set, e.g. a built-in mod's window).</summary>
		public void Clear()
		{
			while (holder.childCount > 0)
				DestroyImmediate(holder.GetChild(0).gameObject);
			settingInterfaces.Clear();
		}

		public Label AddHeader(StructuredText text)
		{
			Label header = Instantiate(headerPrefab, holder);
			header.SetText(text);
			return header;
		}

		public SettingEntryInterface AddEntry(StructuredText label)
		{
			SettingEntryInterface entry = Instantiate(settingEntryInterfacePrefab, holder);
			entry.Label = label;
			return entry;
		}

		[ContextMenu("Test")]
		private void Test()
		{
		}
	}
}
