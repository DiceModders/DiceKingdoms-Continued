using System.Collections.Generic;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>Dropdown over the values listed by <see cref="Values"/> (filled once in Awake).</summary>
	public abstract class SettingInterfaceDropdown<T> : SettingInterface<T>
	{
		[SerializeField]
		private Dropdown dropdown;

		public override bool Interactable
		{
			set
			{
				dropdown.Interactable = value;
			}
		}

		protected abstract IEnumerable<(StructuredText, T)> Values();

		protected void Awake()
		{
			List<(StructuredText label, object value)> entries = new List<(StructuredText label, object value)>();
			foreach ((StructuredText label, T value) in Values())
				entries.Add((label, value));
			dropdown.SetEntries(entries);
			dropdown.onSelect += OnSelect;
		}

		protected override void SetValue(T value)
		{
			dropdown.SelectedValue = value;
		}

		private void OnSelect(object selected)
		{
			setting.Value = (T)selected;
		}
	}
}
