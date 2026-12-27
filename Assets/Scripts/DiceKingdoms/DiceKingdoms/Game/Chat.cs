using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using MLAPI;
using MLAPI.NetworkedVar.Collections;

namespace DiceKingdoms.Game
{
	// Server-written player chat, replicated to every client through a networked list.
	public class Chat : NetworkedBehaviour
	{
		private readonly NetworkedList<Log.Entry> entries = new NetworkedList<Log.Entry>(new List<Log.Entry>());

		public IEnumerable<Log.Entry> Entries => entries;

		// Raised for appended entries; any other list change raises OnOtherChange.
		public event Action<Log.Entry> OnMessage;

		public event Action OnOtherChange;

		protected void Awake()
		{
			entries.OnListChanged += OnEntriesChanged;
		}

		private void OnEntriesChanged(NetworkedListEvent<Log.Entry> changeEvent)
		{
			if (changeEvent.eventType == NetworkedListEvent<Log.Entry>.EventType.Add)
			{
				OnMessage?.Invoke(changeEvent.value);
			}
			else
			{
				OnOtherChange?.Invoke();
			}
		}

		public void AddMessage(FormattableString message)
		{
			AddMessage(new StructuredText(message));
		}

		public void AddMessage(StructuredText message)
		{
			if (!IsServer)
			{
				UnityEngine.Debug.LogWarning("Trying to write chat without being server.");
				return;
			}
			entries.Add(new Log.Entry { Age = 0f, Message = message });
		}
	}
}
