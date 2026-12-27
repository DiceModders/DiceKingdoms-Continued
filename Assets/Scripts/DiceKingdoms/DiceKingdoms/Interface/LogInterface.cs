using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DiceKingdoms.Interface
{
	// Game log panel: one LogMessage per Log entry (last maximumMessages kept); narrower while any window asks for it
	// (RequestShorten / CancelShorten by requester).
	public class LogInterface : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private LogMessage messagePrefab;

		[SerializeField]
		private RectTransform messagesHolder;

		[Header("Constants")]
		[SerializeField]
		private float shortWidth;

		[SerializeField]
		private float longWidth;

		[SerializeField]
		private int maximumMessages;

		public readonly List<LogMessage> messages = new List<LogMessage>();

		private GameState gameState;

		private RectTransform rectTransform;

		private HashSet<Object> shortenRequesters = new HashSet<Object>();

		// Rebuild: cached log callbacks.
		private Action<Log.Entry> onMessage;

		private Action onOtherChange;

		private bool Shorten
		{
			set
			{
				Vector2 size = rectTransform.sizeDelta;
				size.x = value ? shortWidth : longWidth;
				rectTransform.sizeDelta = size;
				LayoutRebuilder.MarkLayoutForRebuild(rectTransform);
			}
		}

		public void RequestShorten(Object o)
		{
			shortenRequesters.Add(o);
			Shorten = true;
		}

		public void CancelShorten(Object o)
		{
			shortenRequesters.Remove(o);
			if (shortenRequesters.Count == 0)
			{
				Shorten = false;
			}
		}

		protected void Awake()
		{
			gameState = FindObjectOfType<GameState>();
			rectTransform = GetComponent<RectTransform>();
			onMessage = Add;
			onOtherChange = Rebuild;
		}

		private void Clear()
		{
			for (int i = 0; i < messages.Count; i++)
			{
				DestroyImmediate(messages[i].gameObject);
			}
			messages.Clear();
		}

		// Built-in Tweaks (event lines on screen, 0 = the game's number).
		private int MaximumMessages => DiceKingdoms.Mods.TweaksQol.Lines(false, maximumMessages);

		private void Add(Log.Entry entry)
		{
			// Built-in Tweaks: every event goes to the History.
			DiceKingdoms.Mods.TweaksQol.Record(false, entry);
			LogMessage message = Instantiate(messagePrefab, messagesHolder);
			message.DisplayDuration = DiceKingdoms.Mods.TweaksQol.Seconds(false, message.DisplayDuration);
			message.Entry = entry;
			messages.Add(message);
			while (messages.Count > MaximumMessages)
			{
				DestroyImmediate(messages[0].gameObject);
				messages.RemoveAt(0);
			}
		}

		// The last maximumMessages entries, oldest first.
		private void Rebuild()
		{
			Clear();
			List<Log.Entry> entries = new List<Log.Entry>(gameState.log.Entries);
			for (int i = Math.Max(0, entries.Count - MaximumMessages); i < entries.Count; i++)
			{
				Add(entries[i]);
			}
		}

		protected void OnEnable()
		{
			gameState.log.OnMessage += onMessage;
			gameState.log.OnOtherChange += onOtherChange;
			Rebuild();
		}

		protected void OnDisable()
		{
			gameState.log.OnMessage -= onMessage;
			gameState.log.OnOtherChange -= onOtherChange;
		}
	}
}
