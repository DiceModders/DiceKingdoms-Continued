using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class SettingInterfaceLobbyCode : SettingInterface<LobbySettings.LobbyCode>
	{
		[Header("References")]
		[SerializeField]
		private Toggle toggle;

		[SerializeField]
		private Label label;

		[SerializeField]
		private BaseButton copyButton;

		private const string CODE_CHARS = "ABCDEFGHJKMPQRST23456789";

		private const int CODE_LENGTH = 7;

		/// <summary>Only the toggle; the copy button stays usable.</summary>
		public override bool Interactable
		{
			set
			{
				toggle.Interactable = value;
			}
		}

		/// <summary>7 random characters of CODE_CHARS (the lobby "code" value).</summary>
		private static string RandomCode()
		{
			System.Text.StringBuilder builder = new System.Text.StringBuilder(CODE_LENGTH);
			for (int i = 0; i < CODE_LENGTH; i++)
				builder.Append(CODE_CHARS[Random.Range(0, CODE_CHARS.Length)]);
			return builder.ToString();
		}

		/// <summary>Exactly 7 characters, all from CODE_CHARS (case-sensitive; callers upper-case first).</summary>
		public static bool IsValidCode(string value)
		{
			if (value.Length != CODE_LENGTH)
				return false;
			for (int i = 0; i < value.Length; i++)
				if (CODE_CHARS.IndexOf(value[i]) < 0)
					return false;
			return true;
		}

		protected void Awake()
		{
			copyButton.onClick += CopyCode;
			toggle.onChange += OnToggleChange;
		}

		// Code label and copy button only while join-by-code is on.
		protected override void SetValue(LobbySettings.LobbyCode value)
		{
			toggle.Value = value.enabled;
			label.gameObject.SetActive(value.enabled);
			copyButton.gameObject.SetActive(value.enabled);
			label.SetText(new StructuredText($"{value.value}"));
		}

		private void CopyCode()
		{
			GUIUtility.systemCopyBuffer = setting.Value.value;
		}

		// Keeps the existing code; a blank one is replaced by a new random code (also when switching off).
		private void OnToggleChange(bool value)
		{
			string code = setting.Value.value;
			setting.Value = new LobbySettings.LobbyCode
			{
				enabled = value,
				value = string.IsNullOrWhiteSpace(code) ? RandomCode() : code
			};
		}
	}
}
