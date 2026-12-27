using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;

namespace DiceKingdoms.Meta
{
	/// <summary>Dropdown over every value of the enum, labelled L("settings.values.{EnumTypeName}.{VALUE}").</summary>
	public class SettingInterfaceEnum<T> : SettingInterfaceDropdown<T> where T : Enum
	{
		protected override IEnumerable<(StructuredText, T)> Values()
		{
			Array values = Enum.GetValues(typeof(T));
			string prefix = "settings.values." + typeof(T).Name + ".";
			List<(StructuredText, T)> entries = new List<(StructuredText, T)>(values.Length);
			foreach (T value in values)
				entries.Add((Label(prefix, value), value));
			return entries;
		}

		// Rebuild: a subclass may label a value itself (the Ukrainian language entry).
		protected virtual StructuredText Label(string prefix, T value)
		{
			return new StructuredText($"{ITextElement.L(prefix + value.ToString())}");
		}
	}
}
