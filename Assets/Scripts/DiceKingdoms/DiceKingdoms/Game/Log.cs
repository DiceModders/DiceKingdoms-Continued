using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using MLAPI;
using MLAPI.NetworkedVar.Collections;

namespace DiceKingdoms.Game
{
	// Server-written game log, replicated to every client through a networked list.
	public class Log : NetworkedBehaviour
	{
		public struct Entry
		{
			private float creationTime;

			// Relative to Time.unscaledTime.
			public float Age
			{
				get
				{
					return UnityEngine.Time.unscaledTime - creationTime;
				}
				set
				{
					creationTime = UnityEngine.Time.unscaledTime - value;
				}
			}

			public StructuredText Message { get; set; }
		}

		private readonly NetworkedList<Entry> entries = new NetworkedList<Entry>(new List<Entry>());

		public IEnumerable<Entry> Entries => entries;

		// Raised for appended entries; any other list change raises OnOtherChange.
		public event Action<Entry> OnMessage;

		public event Action OnOtherChange;

		protected void Awake()
		{
			entries.OnListChanged += OnEntriesChanged;
		}

		private void OnEntriesChanged(NetworkedListEvent<Entry> changeEvent)
		{
			if (changeEvent.eventType == NetworkedListEvent<Entry>.EventType.Add)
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
				UnityEngine.Debug.LogWarning("Trying to log without being server.");
				return;
			}
			entries.Add(new Entry { Age = 0f, Message = message });
		}
	}
}
