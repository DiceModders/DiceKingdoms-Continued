using System;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Settings window: one panel per setting set. Game input is disabled while it is open (so key rebinding
	/// does not trigger actions) and the sets are saved when it closes.
	/// </summary>
	public class SettingSetsInterface : ToggleableWindow
	{
		[SerializeField]
		private SettingSetInterface video;

		[SerializeField]
		private SettingSetInterface audio;

		[SerializeField]
		private SettingSetInterface input;

		[SerializeField]
		private SettingSetInterface game;

		[SerializeField]
		private BaseButton closeButton;

		private Action onClose;

		/// <summary>Rebuild: the Game panel and the close button (templates of the built-in mods' windows).</summary>
		public SettingSetInterface GamePanel => game;

		/// <summary>Rebuild: the Video / Input panels (the screenshot harness builds the mods' rows there).</summary>
		public SettingSetInterface VideoPanel => video;

		public SettingSetInterface InputPanel => input;

		public BaseButton CloseButton => closeButton;

		public InputActionAsset actionsAssets;

		protected void Start()
		{
			SettingSets sets = SettingSets.Instance;
			// Built-in mods: their rows follow each tab's own rows (Game: switches + interface tweaks, Video: looks, Input: build keys).
			DiceKingdoms.Mods.ModSwitchRows.AttachTo(video, DiceKingdoms.Mods.SettingsPage.Video);
			DiceKingdoms.Mods.ModSwitchRows.AttachTo(audio, DiceKingdoms.Mods.SettingsPage.Audio);
			DiceKingdoms.Mods.ModSwitchRows.AttachTo(input, DiceKingdoms.Mods.SettingsPage.Input);
			video.SettingSet = sets.videoSettings;
			audio.SettingSet = sets.audioSettings;
			input.SettingSet = sets.inputSettings;
			DiceKingdoms.Mods.ModSwitchRows.AttachTo(game, DiceKingdoms.Mods.SettingsPage.Game);
			game.SettingSet = sets.gameSettings;
			closeButton.onClick += Close;
		}

		/// <summary>Rebuild: the Settings window is open (the built-in Tweaks keys stay quiet, as the game's own input does).</summary>
		public static bool IsOpen { get; private set; }

		protected void OnEnable()
		{
			IsOpen = true;
			actionsAssets.Disable();
		}

		protected void OnDisable()
		{
			IsOpen = false;
			actionsAssets.Enable();
			SettingSets sets = SettingSets.Instance;
			if (sets != null)
				sets.Save();
		}
	}
}
