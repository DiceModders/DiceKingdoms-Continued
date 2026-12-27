using DiceKingdoms.Interface;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>Event / promotion button opening a URL, shown only in the demo or in the full game as configured.</summary>
	public class MainMenuEvent : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private BaseButton button;

		[SerializeField]
		[Header("Parameters")]
		private bool enableDemo;

		[SerializeField]
		private bool enableFullGame;

		[SerializeField]
		private string url;

		public bool Enable => SteamworksInit.IsSteamAndDemo ? enableDemo : enableFullGame;

		protected void Awake()
		{
			button.onClick += OpenUrl;
		}

		/// <summary>Follows a switch to the demo (About window); SetActive only when the state changes.</summary>
		protected void Update()
		{
			bool enable = Enable;
			GameObject target = button.gameObject;
			if (target.activeSelf != enable)
				target.SetActive(enable);
		}

		private void OpenUrl() => Application.OpenURL(url);
	}
}
