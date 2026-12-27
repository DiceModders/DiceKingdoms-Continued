using System;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The wheels of Casino 1.0.2 and Revive 1.0.1 (WheelArt.cs / WheelWindow.cs / ReviveWindow.cs of the mods), drawn the same way: a disc with
	/// one coloured face per outcome (soft light-to-dark shading, thin gold lines), a wooden rim with gold studs, a gold hub, the game's icons on
	/// the faces turning with the wheel, and a gold pointer at the top that is kicked aside by every line passing under it. Textures are made
	/// once per face layout and kept (DontUnloadUnusedAsset), never per frame.
	/// </summary>
	public static class ModWheelArt
	{
		public static readonly Color Wood = new Color(0.36f, 0.24f, 0.15f);
		public static readonly Color WoodDark = new Color(0.25f, 0.16f, 0.10f);
		public static readonly Color Gold = new Color(0.96f, 0.80f, 0.38f);
		public static readonly Color GoldDark = new Color(0.72f, 0.53f, 0.20f);
		private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

		/// <summary>Face i covers i*step .. (i+1)*step degrees clockwise from the top; <paramref name="faceColors"/>[i] is its colour.</summary>
		public static Texture2D Disc(int size, Color[] faceColors)
		{
			Texture2D tex = Keep(new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp });
			Color[] px = new Color[size * size];
			float c = (size - 1) / 2f, r = size / 2f - 1.5f;
			float rimIn = r * 0.86f, hub = r * 0.16f;
			int n = faceColors.Length;
			float step = 360f / n;
			int studs = n;
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					float dx = x - c, dy = y - c;
					float d = Mathf.Sqrt(dx * dx + dy * dy);
					float angle = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
					if (angle < 0f) angle += 360f;
					Color col;
					if (d > r) col = Clear;
					else if (d > rimIn)
					{
						float t = (d - rimIn) / (r - rimIn);
						col = Color.Lerp(WoodDark, Wood, 1f - Mathf.Abs(t - 0.5f) * 2f);
						float studAngle = (angle / (360f / studs) + 0.5f) % 1f - 0.5f;
						float sx = studAngle * (360f / studs) * Mathf.Deg2Rad * ((rimIn + r) / 2f), sy = d - (rimIn + r) / 2f;
						float sd = Mathf.Sqrt(sx * sx + sy * sy), sr = (r - rimIn) * 0.28f;
						if (sd < sr) col = Color.Lerp(Gold, GoldDark, sd / sr * 0.8f);
						if (d > r - 1.2f) col.a = Mathf.Clamp01(r - d + 0.2f);
					}
					else if (d > rimIn - 2.2f) col = GoldDark;
					else if (d < hub)
					{
						float t = d / hub;
						col = d < hub * 0.45f ? Color.Lerp(Gold, GoldDark, t) : Color.Lerp(GoldDark, WoodDark, (t - 0.45f) * 1.4f);
					}
					else
					{
						int face = Mathf.Min(n - 1, (int)(angle / step));
						float edge = Mathf.Min(angle - face * step, (face + 1) * step - angle) * Mathf.Deg2Rad * d;
						Color baseCol = faceColors[face];
						float shade = Mathf.Lerp(0.82f, 1.06f, (d - hub) / (rimIn - hub));
						col = new Color(Mathf.Clamp01(baseCol.r * shade), Mathf.Clamp01(baseCol.g * shade), Mathf.Clamp01(baseCol.b * shade), 1f);
						if (edge < 1.3f) col = Color.Lerp(GoldDark, Gold, edge / 1.3f);
					}
					px[y * size + x] = col;
				}
			}
			tex.SetPixels(px);
			tex.Apply();
			return tex;
		}

		/// <summary>A gold pointer with a dark outline, pointing down at the face at the top.</summary>
		public static Texture2D Pointer(int width, int height)
		{
			Texture2D tex = Keep(new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp });
			Color[] px = new Color[width * height];
			float mid = (width - 1) / 2f;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float half = (y / (float)(height - 1)) * (width * 0.24f);
					float inside = half - Mathf.Abs(x - mid);
					px[y * width + x] = inside < 0f ? Clear : inside < 2f || y > height - 3 ? WoodDark : Color.Lerp(GoldDark, Gold, y / (float)height);
				}
			}
			tex.SetPixels(px);
			tex.Apply();
			return tex;
		}

		private static Texture2D Keep(Texture2D tex)
		{
			tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
			return tex;
		}

		/// <summary>The face icons as children of the wheel picture (they turn with it), each upright towards the rim.</summary>
		public static void AddIcons(RectTransform picture, Sprite[] icons, float iconSize)
		{
			if (picture == null) return;
			for (int i = picture.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(picture.GetChild(i).gameObject);
			int n = icons.Length;
			for (int i = 0; i < n; i++)
			{
				Sprite sprite = icons[i];
				if (sprite == null) continue;
				float a = (i + 0.5f) * 360f / n;
				float rad = a * Mathf.Deg2Rad;
				RectTransform rect = ModRows.NewRect("Face " + i, picture);
				Vector2 at = new Vector2(0.5f + 0.31f * Mathf.Sin(rad), 0.5f + 0.31f * Mathf.Cos(rad));
				rect.anchorMin = rect.anchorMax = at;
				rect.sizeDelta = new Vector2(iconSize, iconSize);
				rect.anchoredPosition = Vector2.zero;
				rect.localRotation = Quaternion.Euler(0f, 0f, -a);
				Image image = rect.gameObject.AddComponent<Image>();
				image.sprite = sprite;
				image.preserveAspect = true;
				image.raycastTarget = false;
			}
		}

		/// <summary>A sprite of a disc texture (the build bar's wheel button / the top bar).</summary>
		public static Sprite SpriteOf(Texture2D tex)
		{
			Sprite s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
			s.hideFlags = HideFlags.DontUnloadUnusedAsset;
			return s;
		}
	}

	/// <summary>
	/// A wheel in a window: pointer + disc (+ face icons) in one row of the window's body. Turning is done by <see cref="ModWheelSpin"/>, which
	/// runs only while the wheel turns.
	/// </summary>
	public sealed class ModWheelView
	{
		public RectTransform Root;
		public RectTransform Picture;
		public RectTransform PointerRect;
		public RawImage Disc;
		public float Angle;

		/// <summary>Adds the wheel row (height <paramref name="height"/>) to <paramref name="parent"/> (a window body's holder).</summary>
		public static ModWheelView Add(Transform parent, Texture2D disc, Texture2D pointer, float height)
		{
			ModWheelView v = new ModWheelView();
			v.Root = ModRows.NewRect("Wheel", parent);
			LayoutElement layout = v.Root.gameObject.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = height + 30f;
			float size = height;
			v.Picture = ModRows.NewRect("Disc", v.Root);
			v.Picture.anchorMin = v.Picture.anchorMax = new Vector2(0.5f, 0f);
			v.Picture.pivot = new Vector2(0.5f, 0.5f);
			v.Picture.sizeDelta = new Vector2(size, size);
			v.Picture.anchoredPosition = new Vector2(0f, size / 2f + 2f);
			v.Disc = v.Picture.gameObject.AddComponent<RawImage>();
			v.Disc.texture = disc;
			v.Disc.raycastTarget = false;
			v.PointerRect = ModRows.NewRect("Pointer", v.Root);
			v.PointerRect.anchorMin = v.PointerRect.anchorMax = new Vector2(0.5f, 1f);
			v.PointerRect.pivot = new Vector2(0.5f, 1f); // swings from its top, like a flap on a real wheel
			v.PointerRect.sizeDelta = new Vector2(34f, 26f);
			v.PointerRect.anchoredPosition = Vector2.zero;
			RawImage p = v.PointerRect.gameObject.AddComponent<RawImage>();
			p.texture = pointer;
			p.raycastTarget = false;
			return v;
		}

		public void SetDisc(Texture2D disc)
		{
			if (Disc != null) Disc.texture = disc;
		}

		/// <summary>Shows the wheel turned by <paramref name="angle"/> (Unity z degrees).</summary>
		public void Turn(float angle)
		{
			Angle = angle;
			if (Picture != null) Picture.localRotation = Quaternion.Euler(0f, 0f, angle);
		}

		/// <summary>The angle at which face <paramref name="face"/> of <paramref name="count"/> is under the pointer.</summary>
		public static float FaceAngle(int face, int count)
		{
			float step = 360f / count;
			return face < 0 ? 0f : face * step + step / 2f;
		}

		/// <summary>3 to 5 full turns clockwise, ending on <paramref name="face"/> (the mods' formula); <paramref name="done"/> when it stops.</summary>
		public void SpinTo(int face, int count, float seconds, Action done)
		{
			if (Picture == null)
			{
				done?.Invoke();
				return;
			}
			float step = 360f / count;
			float start = Angle % 360f;
			int rounds = 3 + (int)((uint)System.Environment.TickCount % 3u);
			float target = start - (rounds * 360f + Mod(start - FaceAngle(face, count), 360f));
			ModWheelSpin.Start(Picture.gameObject, PointerRect, step, start, target, seconds, a => Angle = a, done);
		}

		private static float Mod(float a, float m)
		{
			a %= m;
			return a < 0f ? a + m : a;
		}
	}

	/// <summary>Turns the wheel with an ease-out, kicks the pointer at every line, then stops and disables itself (mods' WheelSpin / ReviveSpin).</summary>
	public sealed class ModWheelSpin : MonoBehaviour
	{
		private float from, to, time, duration, step, kick;
		private int line;
		private Transform pointer;
		private Action<float> onAngle;
		private Action onDone;

		public bool Running { get; private set; }

		public static ModWheelSpin Start(GameObject target, Transform pointer, float step, float from, float to, float seconds, Action<float> onAngle, Action onDone)
		{
			if (!target.TryGetComponent(out ModWheelSpin spin)) spin = target.AddComponent<ModWheelSpin>();
			spin.from = from;
			spin.to = to;
			spin.time = 0f;
			spin.duration = Mathf.Max(0.1f, seconds);
			spin.step = Mathf.Max(1f, step);
			spin.line = Mathf.FloorToInt(from / spin.step);
			spin.kick = 0f;
			spin.pointer = pointer;
			spin.onAngle = onAngle;
			spin.onDone = onDone;
			spin.Running = true;
			spin.enabled = true;
			return spin;
		}

		private void Update()
		{
			float dt = Time.unscaledDeltaTime;
			time += dt;
			float t = Mathf.Clamp01(time / duration);
			float eased = 1f - Mathf.Pow(1f - t, 4f);
			float angle = Mathf.Lerp(from, to, eased);
			transform.localRotation = Quaternion.Euler(0f, 0f, angle);
			onAngle?.Invoke(angle);
			int now = Mathf.FloorToInt(angle / step);
			if (now != line)
			{
				line = now;
				kick = 1f;
			}
			else kick = Mathf.Max(0f, kick - dt * 7f);
			if (pointer != null) pointer.localRotation = Quaternion.Euler(0f, 0f, 26f * Mathf.SmoothStep(0f, 1f, kick));
			if (t >= 1f) Finish();
		}

		/// <summary>The window closed while the wheel turned: still finish (the Casino's held disasters must run).</summary>
		private void OnDestroy() => Finish();

		private void Finish()
		{
			if (!Running) return;
			Running = false;
			if (pointer != null) pointer.localRotation = Quaternion.identity;
			enabled = false;
			Action done = onDone;
			onDone = null;
			try { done?.Invoke(); }
			catch (Exception e) { Debug.LogWarning("[Mods] wheel: " + e.Message); }
		}
	}
}
