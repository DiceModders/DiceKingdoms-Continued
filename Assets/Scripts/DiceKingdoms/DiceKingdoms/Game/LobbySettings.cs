using System;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Game
{
	[Serializable]
	public class LobbySettings : SettingSet
	{
		public enum TimerSpeed
		{
			FAST = 0,
			SLOW = 1,
			UNLIMITED = 2
		}

		[Serializable]
		public struct LobbyCode
		{
			public bool enabled;

			public string value;
		}

		[Header("lobby")]
		[InspectorName("join-by-code")]
		public Setting<LobbyCode> lobbyCode = new Setting<LobbyCode>();

		[Header("timer")]
		[InspectorName("timer-speed")]
		public Setting<TimerSpeed> timerSpeed = new Setting<TimerSpeed>();

		// No initializer in the original either (left to Unity / JsonUtility).
		[Header("disasters")]
		[InspectorName("multi-meteor")]
		public Setting<bool> multiMeteor;

		[InspectorName("teams")]
		[Header("victory-conditions")]
		public Setting<bool> teams = new Setting<bool>();

		[InspectorName("victory-wonder")]
		public Setting<bool> wonderVictory = new Setting<bool>();

		public bool MultiMeteor => multiMeteor.Value;

		public bool Teams => teams.Value;

		public bool WonderVictory => wonderVictory.Value;
	}
}
