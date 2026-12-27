using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Island colours of a mod civilization (ModCore IslandColours, CivJapan's ground / nature cells): the island ground, the mountains and the
	/// nature models of that civilization's islands draw with recoloured palette copies (made in the editor, <see cref="ModSkins.palettes"/>)
	/// through a MaterialPropertyBlock; shared materials stay untouched. Pooled mountains / nature reused on another island get their block
	/// cleared. Called by IslandGrid when the ground mesh, a mountain or a nature visual is set. Looks only, local.
	/// </summary>
	public static class ModIslandColours
	{
		private static readonly int Palette = Shader.PropertyToID("_ColorPalette");
		private static readonly HashSet<int> coloured = new HashSet<int>();
		private static readonly List<Renderer> renderers = new List<Renderer>(16);
		private static MaterialPropertyBlock block;

		private static int CivOf(IslandGrid grid)
		{
			Island island = grid != null ? grid.island : null;
			PlayerSkins skins = island != null && island.Owner != null ? island.Skins : null;
			return skins != null ? (int)skins.Civilization : -1;
		}

		/// <summary>Ground ("g"), mountain ("h") or nature ("n") renderers under <paramref name="root"/> of <paramref name="grid"/>'s island.</summary>
		public static void Apply(IslandGrid grid, Component root, string set)
		{
			if (root == null || ModSkins.Instance == null || ModSkins.Instance.palettes.Count == 0) return;
			int civ = CivOf(grid);
			bool mod = civ > 4 && ModSkins.HasPalettes(civ);
			if (!mod && coloured.Count == 0) return;
			root.GetComponentsInChildren(true, renderers);
			block ??= new MaterialPropertyBlock();
			for (int i = 0; i < renderers.Count; i++)
			{
				Renderer r = renderers[i];
				if (r == null) continue;
				int id = r.GetInstanceID();
				Material mat = r.sharedMaterial;
				Texture2D copy = mod && mat != null && mat.HasProperty(Palette) ? ModSkins.PaletteFor(civ, set, mat.GetTexture(Palette)) : null;
				if (copy != null)
				{
					r.GetPropertyBlock(block);
					block.SetTexture(Palette, copy);
					r.SetPropertyBlock(block);
					coloured.Add(id);
				}
				else if (coloured.Remove(id))
				{
					r.SetPropertyBlock(null);
				}
			}
			renderers.Clear();
		}
	}
}
