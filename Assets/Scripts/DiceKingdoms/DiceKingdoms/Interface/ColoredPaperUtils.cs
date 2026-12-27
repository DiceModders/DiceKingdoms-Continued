using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using Utility.Silhouette;

namespace DiceKingdoms.Interface
{
	// Recolours a model hierarchy: player palette (cell 7,7 = player colour) and state tints on every colored-paper
	// renderer below it, plus the silhouette (outline) colour.
	public class ColoredPaperUtils : MonoBehaviour
	{
		[Serializable]
		public struct TintColors
		{
			public Color color;

			public Color emission;

			// Tint alpha = strength: (1,1,1,0) / (0,0,0,0) leaves the palette colours unchanged.
			public static readonly TintColors DEFAULT = new TintColors { color = new Color(1f, 1f, 1f, 0f), emission = new Color(0f, 0f, 0f, 0f) };
		}

		private List<ColoredPaperOverrides> coloredPaperOverrides;

		private List<ColoredPaperUtils> children;

		private Silhouette[] silhouettes;

		private ColoredPaperOverrides.Overrides overrides;

		private Color silhouetteColor;

		public PlayerColor PlayerColor
		{
			set => SetColors(value.CustomColorPalette, value.Color);
		}

		/// <summary>
		/// A match model of a player (unit, building, ship, projectile): the owner's colours, or - built-in Tweaks anonymous
		/// attacks - another player's in one grey copy of the local player's (<see cref="DiceKingdoms.Mods.TweaksFeature"/>). Drawing only.
		/// </summary>
		public Player Owner
		{
			set => SetColors(DiceKingdoms.Mods.TweaksFeature.PaletteOf(value), DiceKingdoms.Mods.TweaksFeature.ColorOf(value));
		}

		private void SetColors(Texture palette, Color color)
		{
			Overrides = overrides.WithColorPalette(palette);
			silhouetteColor = color;
			for (int i = 0; i < children.Count; i++)
			{
				children[i].silhouetteColor = silhouetteColor;
			}
			for (int i = 0; i < silhouettes.Length; i++)
			{
				silhouettes[i].Color = silhouetteColor;
			}
		}

		// Nested ColoredPaperUtils only store the value; this component's list already covers their renderers.
		private ColoredPaperOverrides.Overrides Overrides
		{
			set
			{
				overrides = value;
				for (int i = 0; i < children.Count; i++)
				{
					children[i].overrides = value;
				}
				for (int i = 0; i < coloredPaperOverrides.Count; i++)
				{
					coloredPaperOverrides[i].ApplyOverrides(value);
				}
			}
		}

		protected void Awake()
		{
			coloredPaperOverrides = new List<ColoredPaperOverrides>();
			children = new List<ColoredPaperUtils>();
			Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				ColoredPaperOverrides component = ColoredPaperOverrides.GetOrCreateComponent(renderers[i]);
				if (component.AnyIsColoredPaper)
				{
					overrides = component.CurrentOverrides;
					coloredPaperOverrides.Add(component);
				}
			}
			ColoredPaperUtils[] nested = GetComponentsInChildren<ColoredPaperUtils>(true);
			for (int i = 0; i < nested.Length; i++)
			{
				if (nested[i] != this)
				{
					children.Add(nested[i]);
				}
			}
			silhouettes = GetComponentsInChildren<Silhouette>();
		}

		public void Tint(TintColors tint)
		{
			Overrides = new ColoredPaperOverrides.Overrides(overrides.ColorPalette, tint.color, tint.emission);
		}

		public void CopyFrom(ColoredPaperUtils other)
		{
			silhouetteColor = other.silhouetteColor;
			overrides = other.overrides;
			for (int i = 0; i < silhouettes.Length; i++)
			{
				silhouettes[i].Color = silhouetteColor;
			}
			for (int i = 0; i < coloredPaperOverrides.Count; i++)
			{
				coloredPaperOverrides[i].ApplyOverrides(overrides);
			}
		}

		public static void SlowSetPlayerColor(Transform @object, PlayerColor playerColor)
		{
			Renderer[] renderers = @object.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				ColoredPaperOverrides.SlowSetColorPalette(renderers[i], playerColor.CustomColorPalette);
			}
			Silhouette[] found = @object.GetComponentsInChildren<Silhouette>(true);
			for (int i = 0; i < found.Length; i++)
			{
				found[i].Color = playerColor.Color;
			}
		}

		public static void SlowTint(Transform @object, TintColors tint)
		{
			Renderer[] renderers = @object.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				ColoredPaperOverrides.SlowSetTint(renderers[i], tint);
			}
		}
	}
}
