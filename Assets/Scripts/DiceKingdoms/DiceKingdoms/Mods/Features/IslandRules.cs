using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// The LobbyRules island rules (IslandSize.cs of the mod), built into the game's own code paths instead of patching the island prefab:
	/// <list type="bullet">
	/// <item>Host, <c>GameState.SpawnIslands</c>: <see cref="ForSpawn"/> gives the match's grid size and generation parameters (the mod wrote them into
	/// the prefab, which decides the spacing and the generation); while spawning, <see cref="ThinFish"/> keeps a random <c>fishTarget</c> of the fish
	/// (System.Random(length * 31 + fishCount), partial shuffle), before the nature is drawn and synced.</item>
	/// <item>Every computer, first line of <c>IslandGrid.Awake</c> after the freeze: <see cref="OnIslandAwake"/> sets size and parameters while the rules
	/// are fixed (menu and editor islands stay normal), and the soldiers' A* step limit 4000 * (side / 49)^2 for the match
	/// (<see cref="CombatGrid.PathExpansionLimit"/>).</item>
	/// </list>
	/// Island = side x side; radius = round(gameRadius * side / 49 * land / 100) clamped 1 .. side / 2; distanceVerticalScale * 100 / land; hill groups,
	/// forests and rock fields scale with the area; fish maximumDistance * length * 1.15 and the cap lifted on bigger land. With both rules at their
	/// default nothing is touched at all (the mod also re-wrote equal values; the only possible difference is 1 ulp of distanceVerticalScale, host only).
	/// Visual only (this computer): camera panning area and lowest height, the start / focus view capped at a normal island's distance, the sea plane
	/// widened, camera-space canvases and the harvest dice pushed away from the camera (float precision far from the map centre).
	/// </summary>
	public static class IslandRules
	{
		private static bool installed;
		private static bool remembered;
		private static int2 gameSize;
		private static IslandGeneration.Parameters game;
		private static int gameRadius;
		private static int side;       // this match's grid side (0 = the game's)
		private static int fishTarget; // fish per island on bigger land (0 = the game's own placement)
		private static bool spawning;

		/// <summary>This match's grid side, or 0 when the islands have the game's size.</summary>
		public static int Side => side;

		private static float Scale => side > 0 && gameSize.x > 0 ? (float)side / gameSize.x : 1f;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			ModMatch.Started += IslandVisuals.Widen;
			ModMatch.Rejoined += IslandVisuals.Widen; // a rejoined player may not get Started; Widen runs once per match
			ModMatch.Reset += Restore;
			ModMatch.Ended += Restore;
		}

		// ------------------------------------------------------------------ islands

		/// <summary>Host, first thing of SpawnIslands after the freeze: the size and parameters the islands are spaced and generated with.</summary>
		public static void ForSpawn(IslandGrid prefab, out int2 size, out IslandGeneration.Parameters parameters)
		{
			size = prefab.size;
			parameters = prefab.generationParameters;
			Remember(prefab);
			if (!Compute(out int2 s, out IslandGeneration.Parameters p)) return;
			size = s;
			parameters = p;
			spawning = fishTarget > 0;
		}

		/// <summary>Host: SpawnIslands is done (the fish of every island are thinned by now).</summary>
		public static void SpawnDone() => spawning = false;

		/// <summary>First line of IslandGrid.Awake (after the client freeze): every island of a match gets the match size and parameters.</summary>
		public static void OnIslandAwake(IslandGrid grid)
		{
			if (!LobbyRules.Fixed) return; // menu and editor islands stay normal
			Remember(grid);
			if (!Compute(out int2 size, out IslandGeneration.Parameters parameters)) return;
			grid.size = size;
			grid.generationParameters = parameters;
		}

		/// <summary>The game's own values, read once from the first grid (every island comes from the same prefab, which is never changed).</summary>
		private static void Remember(IslandGrid grid)
		{
			if (remembered) return;
			remembered = true;
			game = grid.generationParameters;
			gameSize = grid.size;
			gameRadius = game.hardLimit.radius;
		}

		/// <summary>The match's size and parameters (mod: IslandSize.Apply); false when they are the game's own. Also sets the A* step limit.</summary>
		private static bool Compute(out int2 size, out IslandGeneration.Parameters p)
		{
			size = gameSize;
			p = game;
			bool on = ModFeatures.LobbyRules.IsOn && LobbyRules.Fixed && LobbyRulesFeature.Rules != null && gameRadius > 0 && gameSize.x > 0;
			int s = on ? Odd(Math.Clamp(LobbyRulesFeature.Rules.IslandGrid.Value, gameSize.x, LobbyRulesFeature.MaxGrid)) : gameSize.x;
			int percent = on ? LobbyRulesFeature.Rules.LandSize.Value : 100;
			side = on ? s : 0;
			// soldiers' path search grows with the island (CombatPathLimit.Set: ceil(4000 * (side / game)^2))
			CombatGrid.PathExpansionLimit = s > gameSize.x && gameSize.x > 0
				? (int)Math.Ceiling(DiceKingdoms.Game.Pathfinding.MAX_EXPANSIONS * ((double)s / gameSize.x) * ((double)s / gameSize.x))
				: DiceKingdoms.Game.Pathfinding.MAX_EXPANSIONS;
			fishTarget = 0;
			if (!on || s == gameSize.x && percent == 100) return false;

			size = s == gameSize.x ? gameSize : new int2(s, s);
			// the mod's exact float expression: ((((float)r * (float)side) / gameSide) * percent) / 100f, then Math.Round (to even)
			// (explicit float casts: every step rounded to float, as the mod's CoreCLR code runs it, on every runtime)
			float scaled = (float)((float)((float)(gameRadius * (float)s) / gameSize.x) * percent) / 100f;
			int radius = Math.Clamp((int)Math.Round((float)scaled), 1, s / 2);
			float length = (float)radius / gameRadius, area = length * length;
			p.hardLimit.radius = radius;
			p.altitude.distanceVerticalScale = game.altitude.distanceVerticalScale * 100f / percent;
			p.innerCliffs.numberMains = Times(game.innerCliffs.numberMains, area);
			p.nature.trees.count = Times(game.nature.trees.count, area);
			p.nature.rocks.count = Times(game.nature.rocks.count, area);
			p.nature.fish.maximumDistance = length > 1f ? game.nature.fish.maximumDistance * length * 1.15f : game.nature.fish.maximumDistance;
			p.nature.fish.maxCount = length > 1f ? 1_000_000 : game.nature.fish.maxCount;
			fishTarget = length > 1f ? (int)Math.Round(game.nature.fish.maxCount * area) : 0;
			return true;
		}

		private static int2 Times(int2 range, float factor) => new int2((int)Math.Round(range.x * factor), (int)Math.Round(range.y * factor));

		// a count drawn from a normal distribution: n times the area has n times the average and sqrt(n) times the spread
		private static IslandGeneration.Parameters.Gaussian Times(IslandGeneration.Parameters.Gaussian count, float factor) =>
			new IslandGeneration.Parameters.Gaussian { average = count.average * factor, deviation = count.deviation * MathF.Sqrt(factor) };

		private static int Odd(int n) => n % 2 == 0 ? n + 1 : n;

		/// <summary>
		/// Host, while spawning bigger land, right after the generated nature is copied in and before it is drawn and synced (the mod's
		/// UpdateNatureVisuals prefix): the game fills the fish cap row by row from the bottom, so the cap is lifted for generation and the fish are
		/// thinned here to the target, evenly over the whole coast.
		/// </summary>
		public static void ThinFish(IslandGrid.Layer<NatureTile?> nature)
		{
			if (!spawning || fishTarget <= 0 || nature == null) return;
			NatureTile?[] items = nature.Contents;
			List<int> fish = new List<int>();
			for (int i = 0; i < items.Length; i++)
				if (items[i].HasValue && items[i].GetValueOrDefault() == NatureTile.FISH) fish.Add(i);
			if (fish.Count <= fishTarget) return;
			System.Random random = new System.Random(unchecked(items.Length * 31 + fish.Count));
			for (int k = 0; k < fishTarget; k++)
			{
				int j = random.Next(k, fish.Count);
				(fish[k], fish[j]) = (fish[j], fish[k]);
			}
			int2 size = nature.Size;
			for (int k = fishTarget; k < fish.Count; k++)
				nature[new int2(fish[k] % size.x, fish[k] / size.x)] = null;
			DevLog.Info($"[Mods] island: fish spread evenly: {fishTarget} of {fish.Count}");
		}

		// ------------------------------------------------------------------ end

		private static void Restore()
		{
			side = 0;
			fishTarget = 0;
			spawning = false;
			CombatGrid.PathExpansionLimit = DiceKingdoms.Game.Pathfinding.MAX_EXPANSIONS;
			LobbyRulesFeature.MatchEnded();
			IslandVisuals.Restore();
		}

		// ------------------------------------------------------------------ visual parts

		/// <summary>Camera, sea, HUD canvases and harvest dice on bigger islands (this computer only).</summary>
		internal static class IslandVisuals
		{
			private static readonly List<(Transform t, Vector3 scale)> sea = new List<(Transform, Vector3)>();
			private static readonly List<(Canvas c, float distance)> canvases = new List<(Canvas, float)>();
			private static readonly Dictionary<Transform, Vector3> diceScale = new Dictionary<Transform, Vector3>();
			private static CameraMovement camera;
			private static float gameBound, gameMinHeight;
			private static float mapLo, mapHi, mapNear;
			private static bool widened;

			internal static void Widen()
			{
				try
				{
					float scale = Scale;
					if (scale <= 1f || widened) return;
					widened = true;
					// the start and focus views keep a normal island's distance (Focus(grid).Radius of the game's grid)
					float half = gameSize.x * 0.5f, halfY = gameSize.y * 0.5f;
					CameraMovement.FocusRadiusCap = math.sqrt(half * half + halfY * halfY) * 0.58f;
					camera = UnityEngine.Object.FindFirstObjectByType<CameraMovement>();
					if (camera != null)
					{
						gameBound = camera.BaseHorizontalBound;
						gameMinHeight = camera.MinHeight;
						camera.BaseHorizontalBound = gameBound * scale; // the islands lie further from the map centre
					}
					WidenSea(scale);
					float hud = PushUi(scale);
					// the HUD now sits up to a few units in front of the camera: tall models must not reach into it at the lowest height
					if (camera != null) camera.MinHeight = Math.Max(gameMinHeight, gameMinHeight + hud * 1.5f);
					DevLog.Info($"[Mods] island: big grid x{scale:0.##}: camera, sea and HUD adjusted.");
				}
				catch (Exception e) { Debug.LogWarning("[Mods] island: camera: " + e.Message); }
			}

			/// <summary>The sea objects (large renderers with a water material) widened around their own centre; one search per match.</summary>
			private static void WidenSea(float scale)
			{
				MeshRenderer[] all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
				for (int i = 0; i < all.Length; i++)
				{
					MeshRenderer r = all[i];
					if (r == null) continue;
					Bounds b = r.bounds;
					if (Math.Max(b.size.x, b.size.z) < 100f) continue;
					string mat = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;
					if (mat.IndexOf("water", StringComparison.OrdinalIgnoreCase) < 0 && mat.IndexOf("ocean", StringComparison.OrdinalIgnoreCase) < 0
					    && mat.IndexOf("sea", StringComparison.OrdinalIgnoreCase) < 0) continue;
					Transform t = r.transform;
					sea.Add((t, t.localScale));
					t.localScale = new Vector3(t.localScale.x * scale, t.localScale.y, t.localScale.z * scale);
				}
			}

			/// <summary>
			/// Screen Space - Camera canvases move further from the camera in the same order (nearest 0.11 x 6 x scale, the others packed up to 30 %
			/// behind it; far ones only when they would end up in front), so their vertices stop snapping far from the map centre.
			/// </summary>
			private static float PushUi(float scale)
			{
				List<Canvas> front = new List<Canvas>(), far = new List<Canvas>();
				Canvas[] all = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
				for (int i = 0; i < all.Length; i++)
				{
					Canvas c = all[i];
					if (c == null || c.renderMode != RenderMode.ScreenSpaceCamera) continue;
					Transform parent = c.transform.parent;
					if (parent != null && parent.GetComponentInParent<Canvas>(true) != null) continue;
					canvases.Add((c, c.planeDistance));
					(c.planeDistance >= 2f ? far : front).Add(c);
				}
				float lo = float.MaxValue, hi = 0f;
				for (int i = 0; i < front.Count; i++)
				{
					lo = Math.Min(lo, front[i].planeDistance);
					hi = Math.Max(hi, front[i].planeDistance);
				}
				float nearest = Math.Max(0.11f, lo == float.MaxValue ? 0.11f : lo) * 6f * scale, farthest = nearest;
				mapLo = lo == float.MaxValue ? 0.11f : lo;
				mapHi = hi > mapLo ? hi : mapLo + 1f;
				mapNear = front.Count > 0 ? nearest : 0f;
				for (int i = 0; i < front.Count; i++)
				{
					float t = hi > lo ? (front[i].planeDistance - lo) / (hi - lo) : 0f;
					front[i].planeDistance = nearest * (1f + 0.3f * t);
					farthest = Math.Max(farthest, front[i].planeDistance);
				}
				for (int i = 0; i < far.Count; i++) far[i].planeDistance = Math.Max(far[i].planeDistance, farthest * 1.25f);
				return farthest;
			}

			/// <summary>
			/// HarvestInterface.CreateDices, after the holder got its depth: moved with the same map as the canvases and scaled by the same factor, so
			/// the dice keep their size and place on screen and stay between the same canvases.
			/// </summary>
			public static void PlaceDice(Transform holder)
			{
				if (holder == null || mapNear <= 0f) return;
				if (!diceScale.TryGetValue(holder, out Vector3 baseScale)) diceScale[holder] = baseScale = holder.localScale;
				Vector3 pos = holder.localPosition;
				if (pos.z <= 0f) return;
				float k = mapNear * (1f + 0.3f * (pos.z - mapLo) / (mapHi - mapLo)) / pos.z;
				holder.localPosition = pos * k;
				holder.localScale = baseScale * k;
			}

			internal static void Restore()
			{
				widened = false;
				CameraMovement.FocusRadiusCap = 0f;
				mapNear = 0f;
				if (camera != null)
				{
					if (gameBound != 0f) camera.BaseHorizontalBound = gameBound;
					if (gameMinHeight != 0f) camera.MinHeight = gameMinHeight;
				}
				camera = null;
				gameBound = gameMinHeight = 0f;
				foreach (KeyValuePair<Transform, Vector3> d in diceScale)
					if (d.Key != null) d.Key.localScale = d.Value;
				diceScale.Clear();
				for (int i = 0; i < sea.Count; i++)
					if (sea[i].t != null) sea[i].t.localScale = sea[i].scale;
				sea.Clear();
				for (int i = 0; i < canvases.Count; i++)
					if (canvases[i].c != null) canvases[i].c.planeDistance = canvases[i].distance;
				canvases.Clear();
			}
		}
	}
}
