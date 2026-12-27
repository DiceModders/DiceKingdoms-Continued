using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;
using UnityEngine.InputSystem;
using Utility.Input;
using Utility.Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>About window: version / Steam build / beta branch, and the switch-to-demo button.</summary>
	public class About : ToggleableWindow
	{
		[Header("References")]
		[SerializeField]
		private LocalVersion localVersion;

		[SerializeField]
		private BaseButton closeButton;

		[SerializeField]
		private InputActionReference closeAction;

		[SerializeField]
		private Label aboutLabel;

		[SerializeField]
		private BaseButton switchToDemoButton;

		protected void Start()
		{
			closeButton.onClick += Close;
			switchToDemoButton.Interactable = !SteamworksInit.IsSteamAndDemo && SteamworksInit.IsSteamAndOwnsDemo;
			switchToDemoButton.onClick += SwitchToDemo;
			UpdateContent();
		}

		protected void OnEnable()
		{
			closeAction.action.AddCallback(InputClose);
		}

		protected void OnDisable()
		{
			closeAction.action.RemoveCallback(InputClose);
		}

		private void InputClose(InputAction.CallbackContext context)
		{
			if (context.performed)
				Close();
		}

		private void SwitchToDemo()
		{
			if (SteamworksInit.Instance == null || SteamworksInit.IsSteamAndDemo || !SteamworksInit.IsSteamAndOwnsDemo)
				return;
			SteamworksInit.Instance.SwitchToDemo();
			UpdateContent();
			switchToDemoButton.Interactable = false;
		}

		private void UpdateContent()
		{
			bool steam = SteamClient.IsValid;
			string beta = steam ? SteamApps.CurrentBetaName : null;
			string branch = beta == null ? "default" : "<color=#feae34>" + beta + "</color>";
			int build = steam ? SteamApps.BuildId : 0;
			StructuredText text = new StructuredText(
				$"\n<size=200%>Dice Kingdoms</size>\nby Fivemid Studio\n\n{localVersion.Version.Render} - build <color=#8b9bb4>#{build}</color>\non branch {branch}\n");
			if (SteamworksInit.Instance != null && SteamworksInit.Instance.IsDemo)
				text += $"\n<size=150%><color=#feae34>Demonstration version</color></size>\n";
			aboutLabel.SetText(text);
		}
	}
}
