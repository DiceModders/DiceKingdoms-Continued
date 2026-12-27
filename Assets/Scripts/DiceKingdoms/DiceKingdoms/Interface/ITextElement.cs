using System;
using System.Runtime.InteropServices;
using DiceKingdoms.Game;
using DiceKingdoms.Network;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// One piece of a <see cref="StructuredText"/>. Render returns TextMeshPro rich text: icons are
	/// &lt;sprite name="..."&gt;, colours &lt;color=#RRGGBB&gt;...&lt;/color&gt;.
	/// </summary>
	public interface ITextElement
	{
		/// <summary>Literal text, rendered as is.</summary>
		public struct Raw : ITextElement
		{
			public string value;

			public string Render => value;
		}

		/// <summary>String table entry; {a.N} in the translation is replaced by arguments[N].</summary>
		public struct Localized : ITextElement
		{
			public string key;

			public ITextElement[] arguments;

			public string Render
			{
				get
				{
					StructuredTextStaticReferences refs = StructuredTextStaticReferences.instance;
					string localized = refs != null ? refs.LocalizeString(key) : key;
					return StructuredText.Builder.BuildArgument(localized, arguments).Render();
				}
			}
		}

		public struct Integer : ITextElement
		{
			public int value;

			public string Render => value.ToString();
		}

		public struct Resource : ITextElement
		{
			public DiceKingdoms.Game.Resource value;

			public string Render => TextTags.Sprite(TextTags.ResourceName(value));
		}

		/// <summary>Player name in the player's colour.</summary>
		public struct Player : ITextElement
		{
			private NetRef<DiceKingdoms.Game.Player> valueRef;

			// Both accessors throw on null, as in the original.
			public DiceKingdoms.Game.Player value
			{
				get
				{
					return valueRef;
				}
				set
				{
					valueRef = value.Ref;
				}
			}

			public string Render
			{
				get
				{
					DiceKingdoms.Game.Player player = valueRef?.Value;
					if (player == null)
						return "<unknown>";
					return TextTags.ColorStart(player.Color.Color) + player.UserName + TextTags.COLOR_END;
				}
			}
		}

		/// <summary>Localized team name ("player.team" with the main colour name) in the team's main colour.</summary>
		public struct Team : ITextElement
		{
			private int index;

			public DiceKingdoms.Game.Team value
			{
				get
				{
					return StructuredTextStaticReferences.instance.PlayerColors.Teams[index];
				}
				set
				{
					index = value.Index;
				}
			}

			public string Render
			{
				get
				{
					PlayerColor mainColor = value.MainColor;
					Localized name = new Localized
					{
						key = "player.team",
						arguments = new ITextElement[]
						{
							new Localized { key = "player.color." + mainColor.Name, arguments = System.Array.Empty<ITextElement>() }
						}
					};
					return TextTags.ColorStart(mainColor.Color) + name.Render + TextTags.COLOR_END;
				}
			}
		}

		public struct Disaster : ITextElement
		{
			public DiceKingdoms.Game.Disaster value;

			public string Render => TextTags.Sprite(value.name);
		}

		/// <summary>Building icon in the player's skin and colour (defaults when there is no player).</summary>
		public struct BuildingType : ITextElement
		{
			public DiceKingdoms.Game.BuildingType value;

			private NetRef<DiceKingdoms.Game.Player> playerRef;

			// Null-safe in both directions (original).
			public DiceKingdoms.Game.Player player
			{
				get
				{
					return playerRef?.Value;
				}
				set
				{
					playerRef = value?.Ref;
				}
			}

			private PlayerSkins Skins => player?.Skins ?? StructuredTextStaticReferences.instance.DefaultSkins;

			private PlayerColor Color => player?.Color ?? StructuredTextStaticReferences.instance.DefaultColor;

			public string Render => TextTags.Sprite(Skins.GetBuildingVisualPrefab(value).Icon(Color));
		}

		/// <summary>Dice icon of a housing building type.</summary>
		public struct Dice : ITextElement
		{
			public DiceKingdoms.Game.BuildingType value;

			public string Render => TextTags.Sprite(((BuildingTypeHousing)value).dicePrefab.icon);
		}

		public struct Unit : ITextElement
		{
			public DiceKingdoms.Game.Unit.Type value;

			private NetRef<DiceKingdoms.Game.Player> playerRef;

			// Null-safe in both directions (original).
			public DiceKingdoms.Game.Player player
			{
				get
				{
					return playerRef?.Value;
				}
				set
				{
					playerRef = value?.Ref;
				}
			}

			private PlayerSkins Skins => player?.Skins ?? StructuredTextStaticReferences.instance.DefaultSkins;

			private PlayerColor Color => player?.Color ?? StructuredTextStaticReferences.instance.DefaultColor;

			public string Render => TextTags.Sprite(Skins.GetUnitVisualPrefab(value).Icon(Color));
		}

		public struct Technology : ITextElement
		{
			public DiceKingdoms.Game.Technology value;

			private NetRef<DiceKingdoms.Game.Player> playerRef;

			// Null-safe in both directions (original).
			public DiceKingdoms.Game.Player player
			{
				get
				{
					return playerRef?.Value;
				}
				set
				{
					playerRef = value?.Ref;
				}
			}

			private PlayerSkins Skins => player?.Skins ?? StructuredTextStaticReferences.instance.DefaultSkins;

			private PlayerColor Color => player?.Color ?? StructuredTextStaticReferences.instance.DefaultColor;

			public string Render => TextTags.Sprite(value.Icon(Skins, Color));
		}

		/// <summary>Named sprite of the text sprite asset.</summary>
		public struct OtherIcon : ITextElement
		{
			public string iconName;

			public static readonly OtherIcon AI = new OtherIcon { iconName = "ai" };

			public static readonly OtherIcon CLEAN_TILE = new OtherIcon { iconName = "clean-tile" };

			public static readonly OtherIcon DISCONNECTED = new OtherIcon { iconName = "disconnected" };

			public static readonly OtherIcon HOST = new OtherIcon { iconName = "host" };

			public static readonly OtherIcon HUNGRY = new OtherIcon { iconName = "starvation" };

			public static readonly OtherIcon POPULATION = new OtherIcon { iconName = "population" };

			public static readonly OtherIcon QUESTION_MARK = new OtherIcon { iconName = "question-mark-button" };

			public static readonly OtherIcon RESEARCH = new OtherIcon { iconName = "research" };

			public static readonly OtherIcon SHIP = new OtherIcon { iconName = "ship" };

			public static readonly OtherIcon ATTACK_POWER = new OtherIcon { iconName = "attack-power" };

			public static readonly OtherIcon SHIELD = new OtherIcon { iconName = "shield" };

			public static readonly OtherIcon SCOREBOARD = new OtherIcon { iconName = "scoreboard-button" };

			public string Render => TextTags.Sprite(iconName);
		}

		public interface IStyle : ITextElement
		{
			public interface IColor : ITextElement
			{
				public struct Start : IColor, ITextElement
				{
					public Color color;

					public string Render => TextTags.ColorStart(color);
				}

				[StructLayout((LayoutKind)0, Size = 1)]
				public struct End : IColor, ITextElement
				{
					public static readonly End INSTANCE;

					public string Render => TextTags.COLOR_END;
				}
			}
		}

		/// <summary>Elements rendered one after another (a StructuredText embedded as one element).</summary>
		public struct Array : ITextElement
		{
			public ITextElement[] values;

			public string Render => StructuredText.RenderElements(values);

			public static implicit operator Array(StructuredText text)
			{
				return new Array { values = text.Elements };
			}
		}

		string Render { get; }

		static Localized L(string key, params ITextElement[] arguments)
		{
			return new Localized { key = key, arguments = arguments };
		}

		static Array T(FormattableString formattable)
		{
			return new Array { values = StructuredText.Builder.BuildFormattable(formattable) };
		}
	}

	/// <summary>Rich text tags shared by the text elements.</summary>
	internal static class TextTags
	{
		public const string COLOR_END = "</color>";

		private static readonly string[] resourceNames = BuildResourceNames();

		public static string Sprite(string name) => "<sprite name=\"" + name + "\">";

		// A missing icon (unfinished visual) renders nothing instead of throwing.
		public static string Sprite(UnityEngine.Object icon) => icon != null ? Sprite(icon.name) : string.Empty;

		public static string ColorStart(Color color) => "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">";

		// Lower-case enum name, cached per value.
		public static string ResourceName(DiceKingdoms.Game.Resource resource)
		{
			int index = (int)resource;
			return (uint)index < (uint)resourceNames.Length && resourceNames[index] != null
				? resourceNames[index]
				: resource.ToString().ToLowerInvariant();
		}

		private static string[] BuildResourceNames()
		{
			DiceKingdoms.Game.Resource[] values = (DiceKingdoms.Game.Resource[])Enum.GetValues(typeof(DiceKingdoms.Game.Resource));
			int max = 0;
			for (int i = 0; i < values.Length; i++)
				max = Math.Max(max, (int)values[i]);
			string[] names = new string[max + 1];
			for (int i = 0; i < values.Length; i++)
				names[(int)values[i]] = values[i].ToString().ToLowerInvariant();
			return names;
		}
	}
}
