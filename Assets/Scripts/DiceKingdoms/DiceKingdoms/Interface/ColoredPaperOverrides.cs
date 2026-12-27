using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Per renderer: swaps the "colored paper" materials for cached clones with another palette / tint. One clone per
	// (base material, overrides) pair for the whole game, so identical buildings share materials (SRP Batcher friendly).
	public class ColoredPaperOverrides : MonoBehaviour
	{
		public readonly struct Overrides : IEquatable<Overrides>
		{
			public Texture ColorPalette { get; }

			public Color ColorTint { get; }

			public Color EmissionTint { get; }

			public Overrides(Texture colorPalette, Color colorTint, Color emissionTint)
			{
				ColorPalette = colorPalette;
				ColorTint = colorTint;
				EmissionTint = emissionTint;
			}

			public Overrides WithColorPalette(Texture colorPalette)
			{
				return new Overrides(colorPalette, ColorTint, EmissionTint);
			}

			public Overrides WithColorTint(Color colorTint)
			{
				return new Overrides(ColorPalette, colorTint, EmissionTint);
			}

			public Overrides WithEmissionTint(Color emissionTint)
			{
				return new Overrides(ColorPalette, ColorTint, emissionTint);
			}

			public bool Equals(Overrides other)
			{
				return ReferenceEquals(ColorPalette, other.ColorPalette) && ColorTint.r.Equals(other.ColorTint.r) && ColorTint.g.Equals(other.ColorTint.g) && ColorTint.b.Equals(other.ColorTint.b) && ColorTint.a.Equals(other.ColorTint.a) && EmissionTint.r.Equals(other.EmissionTint.r) && EmissionTint.g.Equals(other.EmissionTint.g) && EmissionTint.b.Equals(other.EmissionTint.b) && EmissionTint.a.Equals(other.EmissionTint.a);
			}

			public override bool Equals(object obj)
			{
				return obj is Overrides other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(ColorPalette, ColorTint, EmissionTint);
			}

			public static bool operator ==(Overrides left, Overrides right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(Overrides left, Overrides right)
			{
				return !left.Equals(right);
			}
		}

		private bool[] isColoredPaper;

		private bool anyIsColoredPaper;

		private Renderer renderer;

		private Material[] baseMaterials;

		private Material[] materials;

		private Overrides overrides;

		public static readonly int COLOR_PALETTE = Shader.PropertyToID("_ColorPalette");

		public static readonly int COLOR_TINT = Shader.PropertyToID("_ColorTint");

		public static readonly int EMISSION_TINT = Shader.PropertyToID("_EmissionTint");

		private static readonly Dictionary<(Material, Overrides), Material> cache = new Dictionary<(Material, Overrides), Material>();

		public Overrides CurrentOverrides => overrides;

		public bool AnyIsColoredPaper => anyIsColoredPaper;

		// A material is colored paper when it has the palette texture and both tints. The current overrides start as the
		// first such material's values, and each base material is registered as its own clone for them.
		public void Init(Renderer renderer, Material[] baseMaterials)
		{
			this.renderer = renderer;
			this.baseMaterials = baseMaterials;
			isColoredPaper = new bool[baseMaterials.Length];
			anyIsColoredPaper = false;
			for (int i = 0; i < baseMaterials.Length; i++)
			{
				Material material = baseMaterials[i];
				bool colored = material.HasTexture(COLOR_PALETTE) && material.HasColor(COLOR_TINT) && material.HasColor(EMISSION_TINT);
				isColoredPaper[i] = colored;
				anyIsColoredPaper |= colored;
			}
			for (int i = 0; i < baseMaterials.Length; i++)
			{
				if (isColoredPaper[i])
				{
					Material material = baseMaterials[i];
					overrides = new Overrides(material.GetTexture(COLOR_PALETTE), material.GetColor(COLOR_TINT), material.GetColor(EMISSION_TINT));
					break;
				}
			}
			if (!anyIsColoredPaper)
			{
				return;
			}
			materials = new Material[baseMaterials.Length];
			for (int i = 0; i < baseMaterials.Length; i++)
			{
				materials[i] = baseMaterials[i];
				if (isColoredPaper[i])
				{
					cache[(baseMaterials[i], overrides)] = baseMaterials[i];
				}
			}
		}

		// Assigns the shared material array only when a slot really changed.
		public void ApplyOverrides(Overrides overrides)
		{
			this.overrides = overrides;
			if (materials == null)
			{
				return;
			}
			bool changed = false;
			for (int i = 0; i < materials.Length; i++)
			{
				if (!isColoredPaper[i])
				{
					continue;
				}
				(Material, Overrides) key = (baseMaterials[i], overrides);
				if (!cache.TryGetValue(key, out Material material))
				{
					material = CreateMaterial(baseMaterials[i], overrides);
					cache[key] = material;
				}
				if (!ReferenceEquals(materials[i], material))
				{
					materials[i] = material;
					changed = true;
				}
			}
			if (changed)
			{
				renderer.sharedMaterials = materials;
			}
		}

		private static Material CreateMaterial(Material baseMaterial, Overrides overrides)
		{
			Material material = Instantiate(baseMaterial);
			material.SetTexture(COLOR_PALETTE, overrides.ColorPalette);
			material.SetColor(COLOR_TINT, overrides.ColorTint);
			material.SetColor(EMISSION_TINT, overrides.EmissionTint);
			return material;
		}

		public static ColoredPaperOverrides GetOrCreateComponent(Renderer renderer)
		{
			if (renderer.TryGetComponent(out ColoredPaperOverrides existing))
			{
				return existing;
			}
			ColoredPaperOverrides created = renderer.gameObject.AddComponent<ColoredPaperOverrides>();
			created.Init(renderer, renderer.sharedMaterials);
			return created;
		}

		public static void SlowSetColorPalette(Renderer renderer, Texture colorPalette)
		{
			GetOrCreateComponent(renderer).SetColorPalette(colorPalette);
		}

		public void SetColorPalette(Texture colorPalette)
		{
			if (anyIsColoredPaper)
			{
				ApplyOverrides(overrides.WithColorPalette(colorPalette));
			}
		}

		public static void SlowSetTint(Renderer renderer, ColoredPaperUtils.TintColors tint)
		{
			GetOrCreateComponent(renderer).SetTint(tint);
		}

		public void SetTint(ColoredPaperUtils.TintColors tint)
		{
			if (anyIsColoredPaper)
			{
				ApplyOverrides(new Overrides(overrides.ColorPalette, tint.color, tint.emission));
			}
		}

		public static void Copy(Renderer source, Renderer target)
		{
			ColoredPaperOverrides from = GetOrCreateComponent(source);
			ColoredPaperOverrides to = target.gameObject.AddComponent<ColoredPaperOverrides>();
			to.Init(target, from.baseMaterials);
			to.ApplyOverrides(from.overrides);
		}
	}
}
