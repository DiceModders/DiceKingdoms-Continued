using System.Collections.Generic;
using UnityEngine;

namespace Utility.Silhouette
{
	/// <summary>
	/// Colour of the see-through silhouette drawn where this model is hidden behind other objects (units, inhabitants,
	/// projectiles, tile cursor parts). As in the original,
	/// the colour bytes are packed into every child renderer's renderingLayerMask
	/// (r | g &lt;&lt; 8 | b &lt;&lt; 16 | a &lt;&lt; 24); the silhouette shader unpacks r, g, b (bytes / 255, used as they are) and
	/// lerps them towards its tint. Per-renderer data, so the SRP batcher keeps batching (no property blocks).
	/// Needs light layers off (the original's HDRP assets have them off too); the mask is a drawing value only.
	/// </summary>
	public class Silhouette : MonoBehaviour
	{
		private static readonly List<Renderer> Renderers = new List<Renderer>();

		private Color color;

		public Color Color
		{
			get => color;
			set
			{
				color = value;
				UpdateRenderers();
			}
		}

		protected void Start()
		{
			UpdateRenderers();
		}

		private void UpdateRenderers()
		{
			Color32 c = color;
			uint mask = c.r | (uint)c.g << 8 | (uint)c.b << 16 | (uint)c.a << 24;
			// A renderer whose mask shares no bit with the pipeline's filter (all bits) is not drawn at all. The
			// colour is (0,0,0,0) only before anyone set it (models are coloured before Start); keep the prefab's mask.
			if (mask == 0) return;
			GetComponentsInChildren(true, Renderers);
			for (int i = 0; i < Renderers.Count; i++)
			{
				Renderers[i].renderingLayerMask = mask;
			}
			Renderers.Clear();
		}
	}
}
