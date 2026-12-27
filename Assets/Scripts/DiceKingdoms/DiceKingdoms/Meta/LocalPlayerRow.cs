using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>The local player's row above the friends list: own avatar and Steam name.</summary>
	public class LocalPlayerRow : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private FriendVisual friendVisual;

		[SerializeField]
		private Label nameLabel;

		protected void Start()
		{
			SteamId me = SteamClient.SteamId;
			friendVisual.FriendId = me;
			nameLabel.SetText(new StructuredText($"{new Friend(me).Name}"));
		}
	}
}
