using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Tweaks 1.0.1, the parts that touch other players:
	/// <list type="bullet">
	/// <item><c>tweaks.anonymousAttacks</c> (Toggle, default off, affectsSimulation = false: never switched off, never blocks a rejoin): while on,
	/// nobody sees who attacks whom - no attacker flags next to the player names (PlayerSummary combat preview), no attack summaries on the
	/// scoreboard (Scoreboard.OnCombatStart skipped), every OTHER player's ships (attack ships and attack previews), units and projectiles in one
	/// grey copy of your own palette and their outlines / target cursors / preview tints in grey (ColoredPaperUtils.Owner, <see cref="PaletteOf"/>,
	/// <see cref="ColorOf"/>); islands and buildings keep their colours (BuildingVisual uses ColoredPaperUtils.PlayerColor). Same set as the mod
	/// 1.0.1 (AnonymousAttacks.cs, AnonymousColours.cs: PlayerColor setter prefix for unit / ship / projectile models, Tint postfix for the
	/// previews); the rebuild also greys the target cursors. Drawing only.</item>
	/// <item>Next host: the lobby host (Steam owner) picks who takes over when he leaves (the top-bar button of the match, <see cref="NextHostUi"/>,
	/// as the mod's top-bar button and window); the game's own candidate list (lobby data "players") then lists that player first, and every
	/// client's HostConsensus picks the first live candidate. Written at once (<see cref="ChooseNextHost"/>, the mod's Enforce) and kept first
	/// by LobbyProtocol.RefreshPlayers before the match.</item>
	/// </list>
	/// The local QoL parts (chat / event log lines and seconds, history, pickaxe / burn keys) are <see cref="TweaksQol"/>.
	/// </summary>
	public static class TweaksFeature
	{
		private static LobbyRule<bool> anonymous;
		private static bool installed;
		private static ulong chosenNextHost;

		// grey palette (one texture, made once per local palette)
		private static Texture2D grey;
		private static Texture greyOf;

		/// <summary>Anonymous attacks are on for this computer (the feature is on and the host's rule says so).</summary>
		public static bool AnonymousActive => anonymous != null && ModFeatures.Tweaks.IsOn && anonymous.Value;

		/// <summary>The chosen next host (Steam id) while this computer owns the lobby and the feature is on; 0 = automatic.</summary>
		public static ulong ChosenNextHost => ModFeatures.Tweaks.IsOn && ModLobby.IsHost ? chosenNextHost : 0UL;

		/// <summary>The choice itself (0 = automatic), for the Next host window.</summary>
		public static ulong NextHostChoice => chosenNextHost;

		/// <summary>The choice changed or was dropped (the chosen player left): the Next host window updates.</summary>
		public static event Action NextHostChanged;

		public enum NextHostResult
		{
			Automatic,
			Done,
			Saved,
			Left
		}

		/// <summary>The lobby host picks the next host (0 = automatic): written into the candidate list at once (the mod's Choose / Enforce).</summary>
		public static NextHostResult ChooseNextHost(ulong steamId)
		{
			chosenNextHost = steamId;
			NextHostResult result = steamId == 0 ? NextHostResult.Automatic : EnforceNextHost();
			ModEvents.Raise(NextHostChanged, "next host");
			return result;
		}

		/// <summary>
		/// Moves the chosen player to the front of the game's candidate list ("players"; the mod's NextHost.Enforce). Before the match the game
		/// rewrites the list every 0.1 s (LobbyProtocol.RefreshPlayers keeps the choice first); during the match nothing rewrites it, so this is
		/// what makes an in-match choice count when the host leaves.
		/// </summary>
		private static NextHostResult EnforceNextHost()
		{
			if (chosenNextHost == 0 || !ModFeatures.Tweaks.IsOn || !ModLobby.IsHost || !ModLobby.Current.HasValue) return NextHostResult.Saved;
			int moved;
			try { moved = Meta.Networking.LobbyProtocol.MoveToFront(ModLobby.Current.Value, chosenNextHost); }
			catch (Exception e)
			{
				Debug.LogWarning("[Mods] next host: " + e.Message);
				return NextHostResult.Saved;
			}
			if (moved == 0)
			{
				chosenNextHost = 0;
				return NextHostResult.Left;
			}
			return moved > 0 ? NextHostResult.Done : NextHostResult.Saved;
		}

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.Tweaks, "tweaks");
			anonymous = KnownRules.RegisterAnonymousAttacks();
			ModLobby.Changed += OnLobbyChanged;
			TweaksQol.Install();
			ModFeatures.Tweaks.MarkAvailable();
		}

		private static void OnLobbyChanged()
		{
			if (chosenNextHost == 0) return;
			if (!ModLobby.InLobby)
			{
				chosenNextHost = 0;
				ModEvents.Raise(NextHostChanged, "next host");
				return;
			}
			IReadOnlyList<LobbyMember> members = ModLobby.Members;
			bool present = false;
			for (int i = 0; i < members.Count && !present; i++) present = members[i].SteamId == chosenNextHost;
			if (!present)
			{
				chosenNextHost = 0; // the chosen player left
				ModEvents.Raise(NextHostChanged, "next host");
				return;
			}
			if (EnforceNextHost() == NextHostResult.Left) ModEvents.Raise(NextHostChanged, "next host");
		}

		/// <summary>
		/// The palette a match model of <paramref name="owner"/> is drawn with: the owner's own, or while anonymous attacks are on and the owner is
		/// another player, the grey copy of the local player's palette. (Mod 1.0.0 swapped the palette in ColoredPaperOverrides.SetColorPalette /
		/// SlowSetColorPalette, which the game never calls, so ships kept the attacker's colours; 1.0.1 hooks the
		/// ColoredPaperUtils.PlayerColor setter for unit / ship / projectile models, the same place as <see cref="DiceKingdoms.Interface.ColoredPaperUtils.Owner"/>.)
		/// </summary>
		public static Texture PaletteOf(Player owner)
		{
			Texture own = owner != null && owner.Color != null ? owner.Color.CustomColorPalette : null;
			if (!Hides(owner)) return own;
			Texture2D mine = Player.LocalPlayer.Color.CustomColorPalette;
			return mine != null ? Grey(mine) : own;
		}

		/// <summary>
		/// The colour of a match marker of <paramref name="owner"/> (model outline, target cursor, ship preview): the owner's colour, or a grey of
		/// the local player's colour's brightness while anonymous attacks hide the owner.
		/// </summary>
		public static Color ColorOf(Player owner)
		{
			Color own = owner != null && owner.Color != null ? owner.Color.Color : Color.white;
			if (!Hides(owner)) return own;
			Color mine = Player.LocalPlayer.Color.Color;
			float l = 0.3f * mine.r + 0.59f * mine.g + 0.11f * mine.b;
			return new Color(l, l, l, own.a);
		}

		/// <summary>True while anonymous attacks are on and <paramref name="owner"/> is another player than this computer's.</summary>
		private static bool Hides(Player owner)
		{
			if (owner == null || !AnonymousActive) return false;
			Player local = Player.LocalPlayer;
			return local != null && local != owner && local.Color != null;
		}

		/// <summary>A grey copy (luminance) of a palette, made once through the GPU (palette textures are not readable).</summary>
		private static Texture2D Grey(Texture2D source)
		{
			if (grey != null && greyOf == source) return grey;
			RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
			RenderTexture previous = RenderTexture.active;
			Graphics.Blit(source, rt);
			RenderTexture.active = rt;
			Texture2D copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
			{
				filterMode = source.filterMode,
				wrapMode = source.wrapMode
			};
			copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
			RenderTexture.active = previous;
			RenderTexture.ReleaseTemporary(rt);
			Color32[] px = copy.GetPixels32();
			for (int i = 0; i < px.Length; i++)
			{
				byte l = (byte)Math.Clamp((int)(0.3f * px[i].r + 0.59f * px[i].g + 0.11f * px[i].b), 0, 255);
				px[i] = new Color32(l, l, l, px[i].a);
			}
			copy.SetPixels32(px);
			copy.Apply(false, true);
			if (grey != null) UnityEngine.Object.Destroy(grey);
			grey = copy;
			greyOf = source;
			return grey;
		}
	}
}
