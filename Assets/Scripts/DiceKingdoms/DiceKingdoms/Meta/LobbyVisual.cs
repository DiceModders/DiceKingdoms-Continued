using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using JetBrains.Annotations;
using Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class LobbyVisual : MonoBehaviour
	{
		public struct Member
		{
			public SteamId playerSteamId;

			[CanBeNull]
			public string aiName;
		}

		[SerializeField]
		[Header("References")]
		private RectTransform grid;

		[SerializeField]
		private BaseButton joinButton;

		[SerializeField]
		private GameObject joiningProgress;

		public Action onJoin = () => { };

		private FriendVisual[] friendVisuals;

		private List<Member> members;

		public bool Joining
		{
			get => joiningProgress.activeSelf;
			set => joiningProgress.SetActive(value);
		}

		public bool Joinable
		{
			get => joinButton.gameObject.activeSelf;
			set => joinButton.gameObject.SetActive(value);
		}

		public IReadOnlyCollection<Member> Members => members;

		protected void Awake()
		{
			joinButton.onClick += () => onJoin();
			friendVisuals = grid.GetComponentsInChildren<FriendVisual>();
		}

		/// <summary>Shows one slot per member (the list is kept by reference) and hides the remaining slots.</summary>
		public void SetMembers(List<Member> members)
		{
			this.members = members;
			int count = members.Count;
			for (int i = 0; i < count && i < friendVisuals.Length; i++)
			{
				FriendVisual visual = friendVisuals[i];
				visual.gameObject.SetActive(true);
				visual.FriendId = members[i].playerSteamId;
				visual.AiName = members[i].aiName;
			}
			for (int i = count; i < friendVisuals.Length; i++)
				friendVisuals[i].gameObject.SetActive(false);
		}
	}
}
