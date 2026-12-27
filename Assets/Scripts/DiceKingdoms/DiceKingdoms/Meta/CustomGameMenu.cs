using System;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class CustomGameMenu : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private BaseButton createButton;

		[SerializeField]
		private BaseButton joinFriendButton;

		[SerializeField]
		private BaseButton joinCodeButton;

		[SerializeField]
		private TextField joinCodeField;

		[SerializeField]
		private BaseButton closeButton;

		private Action m_OnCreate;

		private Action m_OnJoinFriend;

		private Action<string> m_OnJoinCode;

		/// <summary>Last field text validated by Update (re-validated only when the text changes).</summary>
		private string validatedText;

		private string Code => NormalizeCode(joinCodeField.Text);

		public bool Opened => gameObject.activeSelf;

		public event Action OnCreate
		{
			add => m_OnCreate += value;
			remove => m_OnCreate -= value;
		}

		public event Action OnJoinFriend
		{
			add => m_OnJoinFriend += value;
			remove => m_OnJoinFriend -= value;
		}

		public event Action<string> OnJoinCode
		{
			add => m_OnJoinCode += value;
			remove => m_OnJoinCode -= value;
		}

		protected void Start()
		{
			closeButton.onClick += Close;
			createButton.onClick += () => m_OnCreate?.Invoke();
			joinFriendButton.onClick += () => m_OnJoinFriend?.Invoke();
			joinCodeButton.onClick += () => m_OnJoinCode?.Invoke(Code);
		}

		protected void Update()
		{
			string text = joinCodeField.Text;
			if (ReferenceEquals(text, validatedText))
				return;
			validatedText = text;
			joinCodeButton.Interactable = SettingInterfaceLobbyCode.IsValidCode(NormalizeCode(text));
		}

		/// <summary>Opens the menu and pre-fills a valid code from the clipboard (else clears the field).</summary>
		public void Open()
		{
			gameObject.SetActive(true);
			string clipboard = NormalizeCode(GUIUtility.systemCopyBuffer);
			joinCodeField.Text = SettingInterfaceLobbyCode.IsValidCode(clipboard) ? clipboard : string.Empty;
		}

		public void Close()
		{
			gameObject.SetActive(false);
		}

		private static string NormalizeCode(string text) => text.Trim().ToUpperInvariant();
	}
}
