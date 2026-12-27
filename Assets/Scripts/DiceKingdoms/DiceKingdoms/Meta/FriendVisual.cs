using DiceKingdoms.Interface;
using JetBrains.Annotations;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;
using Utility.Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Avatar + tooltip of one Steam friend, AI player or empty slot. Name and status are stateful texts that
	/// rows (FriendRowVisual) also bind to. Refreshed on persona / rich-presence changes of that friend;
	/// the avatar is applied when Steam delivers it (the original re-read it every frame).
	/// </summary>
	public class FriendVisual : MonoBehaviour
	{
		private const string EMPTY_SLOT_NAME = "Empty Slot";

		[SerializeField]
		[Header("References")]
		private Image avatarImage;

		[SerializeField]
		private Sprite defaultAvatar;

		[SerializeField]
		private Sprite aiAvatar;

		[SerializeField]
		private Sprite emptyAvatar;

		[SerializeField]
		private HasToolTip toolTip;

		[SerializeField]
		[Header("Colors")]
		private Color inGameColor;

		[SerializeField]
		private Color onlineColor;

		[SerializeField]
		private Color aiColor;

		private SteamId friendId;

		private string aiName;

		public StatefulText<string> statefulName;

		public StatefulText<(bool isAi, bool isPlayingThisGame, FriendState friendState, string richPresenceStatus, string richPresenceGameType, string richPresenceTurn)> statefulStatus;

		private StatefulText<(StructuredText name, StructuredText status)> statefulTooltip;

		public SteamId FriendId
		{
			get => friendId;
			set
			{
				if (value == friendId)
					return;
				friendId = value;
				if (value.IsValid)
					aiName = null;
				Refresh();
			}
		}

		[CanBeNull]
		public string AiName
		{
			get => aiName;
			set
			{
				if (value == aiName)
					return;
				aiName = value;
				if (aiName != null)
					friendId = default;
				Refresh();
			}
		}

		public bool Empty => !friendId.IsValid && aiName == null;

		protected void Awake()
		{
			statefulName = new StatefulText<string>(string.Empty, RenderName);
			statefulStatus = new StatefulText<(bool, bool, FriendState, string, string, string)>(
				(false, false, FriendState.Offline, string.Empty, string.Empty, string.Empty), RenderStatus);
			statefulTooltip = new StatefulText<(StructuredText, StructuredText)>((StructuredText.EMPTY, StructuredText.EMPTY), RenderTooltip);
			statefulName.OnChange += OnNameChange;
			statefulStatus.OnChange += OnStatusChange;
			toolTip.text = statefulTooltip.Text;
			statefulTooltip.OnChange += OnTooltipChange;
		}

		protected void OnEnable()
		{
			SteamFriends.OnPersonaStateChange += OnFriendUpdate;
			SteamFriends.OnFriendRichPresenceUpdate += OnFriendUpdate;
			SteamworksInit.AvatarLoaded += OnAvatarLoaded;
			Refresh();
		}

		protected void OnDisable()
		{
			SteamFriends.OnPersonaStateChange -= OnFriendUpdate;
			SteamFriends.OnFriendRichPresenceUpdate -= OnFriendUpdate;
			SteamworksInit.AvatarLoaded -= OnAvatarLoaded;
		}

		private void OnFriendUpdate(Friend friend)
		{
			if (friend.Id == friendId)
				Refresh();
		}

		private void OnAvatarLoaded(SteamId id, SteamworksInit.AvatarSize size, Sprite sprite)
		{
			if (size == SteamworksInit.AvatarSize.MEDIUM && id == friendId)
				UpdateAvatar();
		}

		private void Refresh()
		{
			// Before Awake (setter called on a fresh instance) there is nothing to render yet.
			if (statefulName == null)
				return;
			if (friendId.IsValid)
			{
				Friend friend = new Friend(friendId);
				statefulName.State = friend.Name ?? string.Empty;
				statefulStatus.State = (false, friend.IsPlayingThisGame, friend.State,
					friend.GetRichPresence(MainMenu.RichPresenceConsts.STATUS),
					friend.GetRichPresence(MainMenu.RichPresenceConsts.GAME_TYPE),
					friend.GetRichPresence(MainMenu.RichPresenceConsts.TURN));
			}
			else if (aiName != null)
			{
				statefulName.State = aiName;
				statefulStatus.State = (true, false, FriendState.Offline, string.Empty, string.Empty, string.Empty);
			}
			else
			{
				statefulName.State = EMPTY_SLOT_NAME;
				statefulStatus.State = (false, false, FriendState.Offline, string.Empty, string.Empty, string.Empty);
			}
			UpdateAvatar();
		}

		/// <summary>Steam medium avatar (default sprite while loading / missing), AI or empty-slot sprite.</summary>
		private void UpdateAvatar()
		{
			Sprite sprite;
			if (friendId.IsValid)
			{
				if (!SteamworksInit.GetAvatar(friendId, SteamworksInit.AvatarSize.MEDIUM, out sprite))
					sprite = defaultAvatar;
			}
			else
			{
				sprite = aiName != null ? aiAvatar : emptyAvatar;
			}
			avatarImage.sprite = sprite;
		}

		private static StructuredText RenderName(string name) => new StructuredText($"{name}");

		/// <summary>AI / in-game rich presence / Steam persona state, coloured by category.</summary>
		private StructuredText RenderStatus((bool isAi, bool isPlayingThisGame, FriendState friendState, string richPresenceStatus, string richPresenceGameType, string richPresenceTurn) state)
		{
			StructuredText text;
			Color color;
			if (state.isAi)
			{
				text = new StructuredText($"{ITextElement.L("friend.ai")}");
				color = aiColor;
			}
			else if (state.isPlayingThisGame)
			{
				text = MainMenu.RenderRichPresenceStatus(state.richPresenceStatus, state.richPresenceGameType, state.richPresenceTurn);
				color = inGameColor;
			}
			else
			{
				text = new StructuredText($"{ITextElement.L("friend.state." + StateKey(state.friendState))}");
				color = state.friendState == FriendState.Offline ? aiColor : onlineColor;
			}
			return new StructuredText($"{new ITextElement.IStyle.IColor.Start { color = color }}{text}{ITextElement.IStyle.IColor.End.INSTANCE}");
		}

		private static string StateKey(FriendState state)
		{
			switch (state)
			{
				case FriendState.Offline: return "offline";
				case FriendState.Online: return "online";
				case FriendState.Busy: return "busy";
				case FriendState.Away: return "away";
				case FriendState.Snooze: return "snooze";
				default: return "other";
			}
		}

		private static StructuredText RenderTooltip((StructuredText name, StructuredText status) state) =>
			new StructuredText($"{state.name}\n<size=80%>{state.status}");

		private void OnNameChange(StructuredText name) => statefulTooltip.State = (name, statefulTooltip.State.status);

		private void OnStatusChange(StructuredText status) => statefulTooltip.State = (statefulTooltip.State.name, status);

		private void OnTooltipChange(StructuredText text) => toolTip.text = text;
	}
}
