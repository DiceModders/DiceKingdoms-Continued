using System;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using JetBrains.Annotations;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	// Match HUD "back to menu" button: asks for confirmation, then leaves the match (GameState.Exit without error ->
	// the lobby session stops networking and resets the game state, the main menu comes back).
	public class BackToMenu : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private ConfirmModal confirmModal;

		private static Action onConfirm;

		// Built-in mods (Tweaks next host): the lobby host's "next host" button next to this one, as the mod put it in the top-right bar.
		protected void Start()
		{
			DiceKingdoms.Mods.NextHostUi.AttachTo(transform);
			// Built-in Upkeep / Casino / Revive: their top-bar buttons (UiKit TopBar order 21 / 22 / 23), shown only while their rule is on.
			DiceKingdoms.Mods.UpkeepUi.AttachTo(transform);
			DiceKingdoms.Mods.CasinoUi.AttachTo(transform);
			DiceKingdoms.Mods.ReviveUi.AttachTo(transform);
			// Built-in Speed-up (the game host's button, order 24) and Tweaks' History (order 20, the mod's top-bar button).
			DiceKingdoms.Mods.SpeedUpUi.AttachTo(transform);
			DiceKingdoms.Mods.HistoryUi.AttachTo(transform);
		}

		// As in the original: OpenConfirm(EMPTY icon, "{0}" with L("information.back-to-menu"), no cancel action,
		// confirm = FindObjectOfType<GameState>().Exit(null), no don't-show-again id).
		[UsedImplicitly]
		public void ExitToMenu()
		{
			confirmModal.OpenConfirm(StructuredText.EMPTY,
				new StructuredText($"{ITextElement.L("information.back-to-menu")}"), null,
				onConfirm ??= ExitConfirmed, null);
		}

		private static void ExitConfirmed()
		{
			FindFirstObjectByType<GameState>().Exit();
		}
	}
}
