using System;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.UI;
using UiButton = UnityEngine.UI.Button;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The built-in mods' icon buttons of the match HUD's top-right bar (where UiKit's TopBar put the mods' buttons): copies of the bar's own
	/// icon button in a row of their own just LEFT of the bar. The row is outside the bar's layout, so the game's buttons keep exactly their
	/// rects; a hidden mod button takes no room (the row lays out only the active ones, right-aligned against the bar).
	/// </summary>
	public static class ModHudButtons
	{
		private const string RowName = "Mod Buttons";

		/// <summary>The bar's template button (a ButtonIcon in a horizontal row directly under <paramref name="hud"/>), or null.</summary>
		private static ButtonIcon Template(Transform hud)
		{
			if (hud == null) return null;
			foreach (ButtonIcon b in hud.GetComponentsInChildren<ButtonIcon>(true))
			{
				Transform parent = b.transform.parent;
				if (parent == null || parent.parent != hud || parent.GetComponent<HorizontalLayoutGroup>() == null) continue;
				return b;
			}
			return null;
		}

		/// <summary>The row left of the bar (made once per HUD).</summary>
		private static RectTransform Row(ButtonIcon template)
		{
			RectTransform bar = (RectTransform)template.transform.parent;
			Transform found = bar.Find(RowName);
			if (found != null) return (RectTransform)found;
			HorizontalLayoutGroup barRow = bar.GetComponent<HorizontalLayoutGroup>();
			float spacing = barRow != null ? barRow.spacing : 4f;
			Vector2 size = ((RectTransform)template.transform).sizeDelta;
			RectTransform row = ModRows.NewRect(RowName, bar);
			row.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
			row.SetAsFirstSibling();
			row.anchorMin = row.anchorMax = new Vector2(0f, 0.5f);
			row.pivot = new Vector2(1f, 0.5f);
			row.anchoredPosition = new Vector2(-spacing, 0f);
			row.sizeDelta = new Vector2(0f, size.y);
			HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
			layout.spacing = spacing;
			layout.childAlignment = TextAnchor.MiddleRight;
			layout.childControlWidth = layout.childControlHeight = false;
			layout.childForceExpandWidth = layout.childForceExpandHeight = false;
			ContentSizeFitter fit = row.gameObject.AddComponent<ContentSizeFitter>();
			fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			return row;
		}

		/// <summary>
		/// Adds (once per name) an icon button to the row; returns its GameObject (active: add a component that subscribes in Awake and hides
		/// the button while it does not apply), or null without a bar.
		/// <paramref name="order"/>: lower = further left (UiKit's order numbers).
		/// </summary>
		public static GameObject Add(Transform hud, string name, Sprite sprite, Action onClick, int order)
		{
			ButtonIcon template = Template(hud);
			if (template == null) return null;
			RectTransform row = Row(template);
			Transform existing = row.Find(name);
			if (existing != null) return existing.gameObject;
			GameObject copy = ModRows.CloneInactive(template.gameObject, out GameObject stash);
			copy.name = name;
			UiButton unity = copy.GetComponent<UiButton>();
			if (unity != null) unity.onClick = new UiButton.ButtonClickedEvent(); // no click of the template comes along
			ButtonIcon icon = copy.GetComponent<ButtonIcon>();
			if (onClick != null) icon.onClick += onClick;
			if (copy.TryGetComponent(out LayoutElement element)) element.ignoreLayout = false;
			RectTransform r = (RectTransform)copy.transform;
			Vector2 size = ((RectTransform)template.transform).sizeDelta;
			r.SetParent(row, false);
			r.sizeDelta = size;
			copy.AddComponent<Order>().value = order;
			// keep the row sorted by order (left to right)
			int index = 0;
			for (int i = 0; i < row.childCount; i++)
			{
				Transform c = row.GetChild(i);
				if (c == r) continue;
				Order o = c.GetComponent<Order>();
				if (o != null && o.value <= order) index = i + 1;
			}
			r.SetSiblingIndex(Mathf.Min(index, row.childCount - 1));
			UnityEngine.Object.DestroyImmediate(stash);
			SetIcon(copy, sprite);
			return copy;
		}

		// ------------------------------------------------------------------ icon size

		/// <summary>The icon image of a bar button (the game's prefab: Top/Icon).</summary>
		private static Image IconImage(GameObject button)
		{
			Transform t = button != null ? button.transform.Find("Top/Icon") : null;
			return t != null ? t.GetComponent<Image>() : null;
		}

		/// <summary>
		/// Puts <paramref name="sprite"/> on a mod button and sizes it like the game's own bar icons: the game's icon sprites leave a margin
		/// around the drawing, the resource / host / wheel pictures the mods use do not, so the same 24-unit icon rect made them look bigger
		/// and off-centre. The drawing (alpha bounds) is scaled to the game icons' mean drawing size, aspect kept, and its centre put where the
		/// game's drawings are centred. Without a GPU (batch checks) the icon gets UiKit's top-bar fit (70 % of the box, aspect kept).
		/// </summary>
		public static void SetIcon(GameObject button, Sprite sprite)
		{
			ButtonIcon icon = button != null ? button.GetComponent<ButtonIcon>() : null;
			Image image = IconImage(button);
			if (icon == null || image == null || sprite == null) return;
			Order order = button.GetComponent<Order>();
			if (order != null && order.fitted == sprite && icon.Icon == sprite) return;
			icon.Icon = sprite;
			RectTransform r = image.rectTransform;
			Transform bar = button.transform.parent != null ? button.transform.parent.parent : null; // row -> bar
			(float box, float fill, Vector2 centre) = Reference(bar);
			image.preserveAspect = true;
			image.type = Image.Type.Simple;
			r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
			r.localScale = Vector3.one;
			Rect vis = VisibleRect(sprite);
			Vector2 px = sprite.rect.size;
			float drawn = Mathf.Max(vis.width * px.x, vis.height * px.y);
			if (vis.width <= 0f || drawn < 1f)
			{
				r.sizeDelta = Vector2.one * (box * 0.7f);
				r.anchoredPosition = Vector2.zero;
			}
			else
			{
				float k = box * fill / drawn; // canvas units per sprite pixel
				r.sizeDelta = px * k;
				r.anchoredPosition = new Vector2((0.5f - vis.center.x) * px.x * k, (0.5f - vis.center.y) * px.y * k) + centre * box;
			}
			if (order != null) order.fitted = sprite;
		}

		private static readonly System.Collections.Generic.Dictionary<Sprite, Rect> visible = new System.Collections.Generic.Dictionary<Sprite, Rect>();

		/// <summary>
		/// The game's bar icons: icon box (the icon rect's smaller side, 24), the mean drawn share of it (largest side of the drawing) and the
		/// mean offset of the drawing's centre from the box centre (in box units). Without measurements: 24, 0.7, centred.
		/// </summary>
		private static (float box, float fill, Vector2 centre) Reference(Transform bar)
		{
			float box = 24f, fill = 0f;
			Vector2 centre = Vector2.zero;
			int n = 0;
			if (bar != null)
				foreach (ButtonIcon b in bar.GetComponentsInChildren<ButtonIcon>(true))
				{
					if (b.transform.parent != bar) continue; // the game's own buttons only (not the mod row)
					Image img = IconImage(b.gameObject);
					if (img == null || img.sprite == null) continue;
					Vector2 size = img.rectTransform.rect.size;
					if (size.x < 1f) size = img.rectTransform.sizeDelta;
					Rect vis = VisibleRect(img.sprite);
					if (vis.width <= 0f) continue;
					box = Mathf.Min(size.x, size.y);
					// drawn share of the box with the game's Simple stretch (no aspect kept: the sprite fills the rect)
					fill += Mathf.Max(vis.width, vis.height);
					centre += vis.center - new Vector2(0.5f, 0.5f);
					n++;
				}
			if (n == 0) return (box, 0.7f, Vector2.zero);
			return (box, fill / n, centre / n);
		}

		/// <summary>
		/// The drawn part (alpha above ~10 %) of a sprite, as a rect in 0..1 of the sprite's rect; measured once per sprite through a small
		/// GPU copy (atlas textures are not readable). Empty rect when it cannot be measured (no graphics device).
		/// </summary>
		public static Rect VisibleRect(Sprite sprite)
		{
			if (sprite == null) return default;
			if (visible.TryGetValue(sprite, out Rect cached)) return cached;
			Rect result = default;
			try { result = Measure(sprite); }
			catch (Exception e) { Debug.LogWarning("[Mods] icon measure failed for " + sprite.name + ": " + e.Message); }
			visible[sprite] = result;
			return result;
		}

		private static readonly System.Collections.Generic.Dictionary<Sprite, Color> colours = new System.Collections.Generic.Dictionary<Sprite, Color>();

		/// <summary>The mean colour (sRGB) of a sprite's solid drawing; false when it could not be measured.</summary>
		public static bool VisibleColor(Sprite sprite, out Color colour)
		{
			colour = Color.white;
			if (sprite == null) return false;
			VisibleRect(sprite); // measures once
			return colours.TryGetValue(sprite, out colour);
		}

		/// <summary>
		/// The colour the game's own bar icons are drawn in (mean of their solid drawings, sRGB), for a mod icon drawn in code; a light grey
		/// when it cannot be measured (no GPU).
		/// </summary>
		public static Color BarIconColour(Transform hud)
		{
			ButtonIcon template = Template(hud);
			Transform bar = template != null ? template.transform.parent : null;
			float r = 0f, g = 0f, b = 0f;
			int n = 0;
			if (bar != null)
				foreach (ButtonIcon icon in bar.GetComponentsInChildren<ButtonIcon>(true))
				{
					if (icon.transform.parent != bar) continue;
					Image img = IconImage(icon.gameObject);
					if (img == null || !VisibleColor(img.sprite, out Color c)) continue;
					r += c.r * img.color.r;
					g += c.g * img.color.g;
					b += c.b * img.color.b;
					n++;
				}
			return n == 0 ? new Color(0.86f, 0.86f, 0.88f, 1f) : new Color(r / n, g / n, b / n, 1f);
		}

		private static Rect Measure(Sprite sprite)
		{
			Texture2D tex = sprite.texture;
			if (tex == null) return default;
			Rect tr = sprite.textureRect;
			int w = Mathf.Max(1, Mathf.RoundToInt(tr.width)), h = Mathf.Max(1, Mathf.RoundToInt(tr.height));
			Color32[] pixels;
			if (tex.isReadable)
				pixels = Array.ConvertAll(tex.GetPixels(Mathf.RoundToInt(tr.x), Mathf.RoundToInt(tr.y), w, h), c => (Color32)c);
			else
			{
				if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return default;
				float scale = Mathf.Min(1f, 256f / Mathf.Max(w, h));
				w = Mathf.Max(1, Mathf.RoundToInt(w * scale));
				h = Mathf.Max(1, Mathf.RoundToInt(h * scale));
				RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
				RenderTexture previous = RenderTexture.active;
				Texture2D read = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
				try
				{
					Graphics.Blit(tex, rt, new Vector2(tr.width / tex.width, tr.height / tex.height), new Vector2(tr.x / tex.width, tr.y / tex.height));
					RenderTexture.active = rt;
					read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
					read.Apply(false);
					pixels = read.GetPixels32();
				}
				finally
				{
					RenderTexture.active = previous;
					RenderTexture.ReleaseTemporary(rt);
					if (Application.isPlaying) UnityEngine.Object.Destroy(read);
					else UnityEngine.Object.DestroyImmediate(read);
				}
			}
			int x0 = w, y0 = h, x1 = -1, y1 = -1;
			double r = 0, g = 0, b = 0, wsum = 0;
			// a GPU copy of an sRGB texture in a linear project reads back linear values: the drawing's colour is turned back to sRGB below
			bool toGamma = !tex.isReadable && QualitySettings.activeColorSpace == ColorSpace.Linear;
			for (int y = 0; y < h; y++)
				for (int x = 0; x < w; x++)
				{
					Color32 p = pixels[y * w + x];
					if (p.a <= 25) continue;
					if (x < x0) x0 = x;
					if (x > x1) x1 = x;
					if (y < y0) y0 = y;
					if (y > y1) y1 = y;
					if (p.a < 200) continue; // the colour of the solid inside (edges blend with the background)
					r += p.r;
					g += p.g;
					b += p.b;
					wsum += 1;
				}
			if (x1 < 0) return default;
			if (wsum > 0)
			{
				Color c = new Color((float)(r / wsum / 255.0), (float)(g / wsum / 255.0), (float)(b / wsum / 255.0), 1f);
				if (toGamma) c = new Color(Mathf.LinearToGammaSpace(c.r), Mathf.LinearToGammaSpace(c.g), Mathf.LinearToGammaSpace(c.b), 1f);
				colours[sprite] = c;
			}
			// texture rect -> sprite rect (a tightly packed sprite's texture rect sits inside its rect, offset by the padding)
			Vector4 pad = UnityEngine.Sprites.DataUtility.GetPadding(sprite);
			Vector2 size = sprite.rect.size;
			float sx = tr.width / w, sy = tr.height / h;
			return Rect.MinMaxRect((pad.x + x0 * sx) / size.x, (pad.y + y0 * sy) / size.y, (pad.x + (x1 + 1) * sx) / size.x, (pad.y + (y1 + 1) * sy) / size.y);
		}

		/// <summary>The game's tooltip of a mod button (HasToolTip on the copy), when it has one.</summary>
		public static void SetTooltip(GameObject button, string text)
		{
			if (button == null) return;
			HasToolTip tip = button.GetComponent<HasToolTip>();
			if (tip != null) tip.text = ModRows.Raw(text);
		}

		private sealed class Order : MonoBehaviour
		{
			public int value;
			public Sprite fitted;
		}
	}
}
