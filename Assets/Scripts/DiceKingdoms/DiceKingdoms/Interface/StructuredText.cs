using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.Localization;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Text made of <see cref="ITextElement"/>s, built from an interpolated string: literal parts become Raw,
	/// each hole becomes an element by type (see Builder). Rendered lazily and cached per selected locale.
	/// </summary>
	public class StructuredText
	{
		/// <summary>Turns interpolated strings and values into elements.</summary>
		public class Builder
		{
			private readonly List<ITextElement> elements = new List<ITextElement>();

			private static readonly DiceKingdoms.Game.Resource[] resources =
				(DiceKingdoms.Game.Resource[])Enum.GetValues(typeof(DiceKingdoms.Game.Resource));

			// Reused by the static helpers; elements are copied out before anything renders.
			private static readonly Builder shared = new Builder();

			private static bool sharedInUse;

			/// <summary>
			/// "{x.name}" token of a string value: a.N = arguments[N], b.building-name = building icon (local player),
			/// d.disaster = disaster icon, o.icon = other icon, r.resource = resource icon. Null keeps the token as text.
			/// </summary>
			private ITextElement ParseTextElementInBrackets(string value, ITextElement[] arguments)
			{
				if (value.Length < 3 || value[1] != '.')
					return null;
				string name = value.Substring(2);
				StructuredTextStaticReferences refs;
				switch (value[0])
				{
					case 'a':
						if (arguments == null || !int.TryParse(name, out int index) || index < 0 || index >= arguments.Length)
							return null;
						return arguments[index];
					case 'b':
						refs = StructuredTextStaticReferences.instance;
						if (refs == null)
							return null;
						DiceKingdoms.Game.BuildingType[] types = refs.BuildingTypes.Types;
						for (int i = 0; i < types.Length; i++)
						{
							if (types[i].ToString() == name)
								return new ITextElement.BuildingType { value = types[i], player = Player.LocalPlayer };
						}
						return null;
					case 'd':
						refs = StructuredTextStaticReferences.instance;
						if (refs == null)
							return null;
						DiceKingdoms.Game.Disaster[] disasters = refs.Disasters.Values;
						for (int i = 0; i < disasters.Length; i++)
						{
							if (disasters[i].name == name)
								return new ITextElement.Disaster { value = disasters[i] };
						}
						return null;
					case 'o':
						switch (name)
						{
							case "clean-tile": return ITextElement.OtherIcon.CLEAN_TILE;
							case "hungry": return ITextElement.OtherIcon.HUNGRY;
							case "population": return ITextElement.OtherIcon.POPULATION;
							case "question-mark": return ITextElement.OtherIcon.QUESTION_MARK;
							case "research": return ITextElement.OtherIcon.RESEARCH;
							case "ship": return ITextElement.OtherIcon.SHIP;
							case "scoreboard": return ITextElement.OtherIcon.SCOREBOARD;
							default: return null;
						}
					case 'r':
						if (!Enum.TryParse(name, true, out DiceKingdoms.Game.Resource resource))
							return null;
						return new ITextElement.Resource { value = resource };
					default:
						return null;
				}
			}

			/// <summary>Literal format parts become Raw; each hole is converted by AddElement (format specifiers are ignored).</summary>
			public void Add(FormattableString formattable, ITextElement[] arguments = null)
			{
				if (formattable == null)
					return;
				// Built-in mods: a "game:" translation of a format written in the game's code (local only; skipped when none exist).
				if (DiceKingdoms.Mods.ModTexts.HasLiterals)
					formattable = DiceKingdoms.Mods.ModTexts.TranslateLiteral(formattable);
				string format = formattable.Format;
				int length = format.Length;
				int i = 0;
				int argument = 0;
				while (i < length)
				{
					if (format[i] == '{')
					{
						while (i < length && format[i] != '}')
							i++;
						i++;
						AddElement(formattable.GetArgument(argument++), arguments);
					}
					else
					{
						int start = i;
						while (i < length && format[i] != '{')
							i++;
						elements.Add(new ITextElement.Raw { value = format.Substring(start, i - start) });
					}
				}
			}

			public ITextElement[] BuildElements()
			{
				return elements.ToArray();
			}

			public StructuredText Build()
			{
				return new StructuredText(elements.ToArray());
			}

			// Hole conversion, in the original's match order.
			private void AddElement(object element, ITextElement[] arguments)
			{
				switch (element)
				{
					case null:
						elements.Add(new ITextElement.Raw { value = string.Empty });
						return;
					case ITextElement textElement:
						elements.Add(textElement);
						return;
					case StructuredText text:
						elements.AddRange(text.Elements);
						return;
					case string value:
						AddString(value, arguments);
						return;
					case int integer:
						elements.Add(new ITextElement.Integer { value = integer });
						return;
					case DiceKingdoms.Game.Resource resource:
						elements.Add(new ITextElement.Resource { value = resource });
						return;
					case ResourceAmount amount:
						AddResourceAmount(amount);
						return;
					case Color color:
						elements.Add(new ITextElement.IStyle.IColor.Start { color = color });
						return;
					case Player player:
						elements.Add(new ITextElement.Player { value = player });
						return;
					case DiceKingdoms.Game.Team team:
						elements.Add(new ITextElement.Team { value = team });
						return;
				}

				ITuple pair = element is ITuple tuple && tuple.Length == 2 ? tuple : null;
				if (pair != null && pair[0] is DiceKingdoms.Game.BuildingType pairBuilding && pair[1] is Player buildingOwner)
				{
					elements.Add(new ITextElement.BuildingType { value = pairBuilding, player = buildingOwner });
					return;
				}
				if (element is BuildingTypeHousing housing)
				{
					elements.Add(new ITextElement.Dice { value = housing });
					return;
				}
				if (pair != null && pair[0] is DiceKingdoms.Game.Unit.Type unitType && pair[1] is Player unitOwner)
				{
					elements.Add(new ITextElement.Unit { value = unitType, player = unitOwner });
					return;
				}
				if (element is DiceKingdoms.Game.Disaster disaster)
				{
					elements.Add(new ITextElement.Disaster { value = disaster });
					return;
				}
				if (pair != null && pair[0] is DiceKingdoms.Game.Technology technology && pair[1] is Player technologyOwner)
				{
					elements.Add(new ITextElement.Technology { value = technology, player = technologyOwner });
					return;
				}
				elements.Add(new ITextElement.Raw { value = element.ToString() });
			}

			// Splits "{x.name}" tokens out of a string; unknown tokens stay text.
			private void AddString(string value, ITextElement[] arguments)
			{
				if (value.IndexOf('{') < 0)
				{
					elements.Add(new ITextElement.Raw { value = value });
					return;
				}
				int last = 0;
				for (Match match = bracketsRegex.Match(value); match.Success; match = match.NextMatch())
				{
					if (match.Index != last)
					{
						elements.Add(new ITextElement.Raw { value = value.Substring(last, match.Index - last) });
						last = match.Index;
					}
					ITextElement parsed = ParseTextElementInBrackets(match.Groups[1].Value, arguments);
					if (parsed != null)
					{
						elements.Add(parsed);
						last = match.Index + match.Length;
					}
				}
				if (last < value.Length)
					elements.Add(new ITextElement.Raw { value = value.Substring(last) });
			}

			// Space separated per resource: "N<icon>" when N > 3 and the total is at least 6, else the icon N times.
			private void AddResourceAmount(ResourceAmount amount)
			{
				bool first = true;
				for (int r = 0; r < resources.Length; r++)
				{
					DiceKingdoms.Game.Resource resource = resources[r];
					int count = amount[resource];
					if (count < 1)
						continue;
					if (!first)
						elements.Add(new ITextElement.Raw { value = " " });
					first = false;
					if (count > 3 && amount.Total >= 6)
					{
						elements.Add(new ITextElement.Integer { value = count });
						elements.Add(new ITextElement.Resource { value = resource });
					}
					else
					{
						for (int i = 0; i < count; i++)
							elements.Add(new ITextElement.Resource { value = resource });
					}
				}
			}

			internal static ITextElement[] BuildFormattable(FormattableString formattable)
			{
				Builder builder = Rent();
				builder.Add(formattable);
				ITextElement[] result = builder.elements.ToArray();
				Return(builder);
				return result;
			}

			// Localized value: the translated string parsed with the element's arguments (original wraps it in $"{value}").
			internal static StructuredText BuildArgument(string value, ITextElement[] arguments)
			{
				Builder builder = Rent();
				builder.AddElement(value, arguments);
				ITextElement[] result = builder.elements.ToArray();
				Return(builder);
				return new StructuredText(result);
			}

			private static Builder Rent()
			{
				if (sharedInUse)
					return new Builder();
				sharedInUse = true;
				return shared;
			}

			private static void Return(Builder builder)
			{
				if (builder != shared)
					return;
				shared.elements.Clear();
				sharedInUse = false;
			}
		}

		private static readonly Regex bracketsRegex = new Regex(@"{([\w.-]+)}");

		public static readonly StructuredText EMPTY = new StructuredText(Array.Empty<ITextElement>());

		private static readonly Stack<StringBuilder> stringBuilders = new Stack<StringBuilder>();

		private Locale renderCacheLocale;

		private string renderCache;

		public ITextElement[] Elements { get; }

		public ITextElement.Array ToTextElement => new ITextElement.Array { values = Elements };

		public StructuredText(ITextElement[] elements)
		{
			Elements = elements;
		}

		public StructuredText(FormattableString formattable)
		{
			Elements = Builder.BuildFormattable(formattable);
		}

		/// <summary>Rich text for the selected locale; re-rendered only when the locale changed.</summary>
		public string Render()
		{
			StructuredTextStaticReferences refs = StructuredTextStaticReferences.instance;
			Locale locale = refs != null && refs.LocalizationSettings != null ? refs.LocalizationSettings.GetSelectedLocale() : null;
			if (renderCache != null && locale == renderCacheLocale)
				return renderCache;
			renderCache = RenderElements(Elements);
			renderCacheLocale = locale;
			return renderCache;
		}

		public static StructuredText operator +(StructuredText lhs, FormattableString formattable)
		{
			return Concat(lhs?.Elements, Builder.BuildFormattable(formattable));
		}

		public static StructuredText operator +(StructuredText lhs, StructuredText rhs)
		{
			return Concat(lhs?.Elements, rhs?.Elements);
		}

		/// <summary>"12" or "12.5" with the decimal point tightened (cspace -0.2em); trailing zero fraction dropped.</summary>
		public static string RenderFloat(float value, int decimals = 1)
		{
			int scale = 1;
			for (int i = 0; i < decimals; i++)
				scale *= 10;
			int scaled = (int)Mathf.Round(scale * value);
			// Sign handled once (the original printed "-1.-5" for negatives).
			string sign = scaled < 0 ? "-" : string.Empty;
			if (scaled < 0)
				scaled = -scaled;
			int whole = scaled / scale;
			int fraction = scaled % scale;
			if (fraction == 0)
				return sign + whole;
			return sign + whole + "<cspace=-0.2em>." + fraction.ToString().PadLeft(decimals, '0') + "</cspace>";
		}

		internal static string RenderElements(ITextElement[] values)
		{
			if (values == null || values.Length == 0)
				return string.Empty;
			if (values.Length == 1)
				return values[0]?.Render ?? string.Empty;
			StringBuilder builder = stringBuilders.Count > 0 ? stringBuilders.Pop() : new StringBuilder(64);
			for (int i = 0; i < values.Length; i++)
			{
				if (values[i] != null)
					builder.Append(values[i].Render);
			}
			string result = builder.ToString();
			builder.Clear();
			stringBuilders.Push(builder);
			return result;
		}

		private static StructuredText Concat(ITextElement[] lhs, ITextElement[] rhs)
		{
			lhs ??= Array.Empty<ITextElement>();
			rhs ??= Array.Empty<ITextElement>();
			ITextElement[] elements = new ITextElement[lhs.Length + rhs.Length];
			Array.Copy(lhs, elements, lhs.Length);
			Array.Copy(rhs, 0, elements, lhs.Length, rhs.Length);
			return new StructuredText(elements);
		}
	}
}
