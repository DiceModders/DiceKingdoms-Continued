using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Utility.Input;

namespace DiceKingdoms.Interface
{
	// In-game chat: one LogMessage per chat entry (last maximumMessages kept). The chat action opens the field
	// (camera and building input disabled) and a second press sends; while open every chat and log line stays visible.
	public class ChatInterface : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private LogMessage messagePrefab;

		[SerializeField]
		private RectTransform messagesHolder;

		[SerializeField]
		private TextField chatField;

		[SerializeField]
		private InputActionReference chatAction;

		[SerializeField]
		private InputActionMaps inputActionMaps;

		[SerializeField]
		private GameObject background;

		[SerializeField]
		private LogInterface logInterface;

		[SerializeField]
		private Sound messageSound;

		[Header("Constants")]
		[SerializeField]
		private float displayAllMessagesAfterChatDuration;

		[SerializeField]
		private int maximumMessages;

		[SerializeField]
		private float2 inGameAnchoredPosition;

		[SerializeField]
		private float2 inGameSizeDelta;

		private readonly List<LogMessage> messages = new List<LogMessage>();

		private GameState gameState;

		private RectTransform rectTransform;

		private readonly List<InputActionMaps.DisableToken> disabledInputs = new List<InputActionMaps.DisableToken>();

		// Rebuild: cached callbacks (one delegate each instead of one per subscribe).
		private Action<Log.Entry> onMessage;

		private Action onOtherChange;

		private Action<InputAction.CallbackContext> onChatInput;

		private Action onEndEdit;

		protected void Awake()
		{
			gameState = FindObjectOfType<GameState>();
			rectTransform = GetComponent<RectTransform>();
			onMessage = Add;
			onOtherChange = Rebuild;
			onChatInput = InputChat;
			onEndEdit = OnEndEditChat;
			// Built-in Tweaks: once per match scene, the start of a new History (Tweaks' ChatInterface.Awake prefix).
			DiceKingdoms.Mods.TweaksQol.MatchUiCreated();
			gameState.onStartGame += () =>
			{
				rectTransform.anchoredPosition = inGameAnchoredPosition;
				rectTransform.sizeDelta = inGameSizeDelta;
			};
		}

		private void Clear()
		{
			for (int i = 0; i < messages.Count; i++)
			{
				DestroyImmediate(messages[i].gameObject);
			}
			messages.Clear();
		}

		// Built-in Tweaks (chat lines on screen, 0 = the game's number; the mod set the game's maximumMessages field).
		private int MaximumMessages => DiceKingdoms.Mods.TweaksQol.Lines(true, maximumMessages);

		private void Add(Log.Entry entry)
		{
			// Built-in Tweaks: every chat line goes to the History (also the ones the game drops).
			DiceKingdoms.Mods.TweaksQol.Record(true, entry);
			if (AudioSources.instance != null)
			{
				AudioSources.instance.Play(messageSound, null);
			}
			LogMessage message = Instantiate(messagePrefab, messagesHolder);
			message.DisplayDuration = DiceKingdoms.Mods.TweaksQol.Seconds(true, message.DisplayDuration);
			message.Entry = entry;
			messages.Add(message);
			while (messages.Count > MaximumMessages)
			{
				DestroyImmediate(messages[0].gameObject);
				messages.RemoveAt(0);
			}
		}

		// The last maximumMessages chat entries, oldest first.
		private void Rebuild()
		{
			Clear();
			List<Log.Entry> entries = new List<Log.Entry>(gameState.chat.Entries);
			for (int i = Math.Max(0, entries.Count - MaximumMessages); i < entries.Count; i++)
			{
				Add(entries[i]);
			}
		}

		protected void OnEnable()
		{
			gameState.chat.OnMessage += onMessage;
			gameState.chat.OnOtherChange += onOtherChange;
			chatAction.action.AddCallback(onChatInput);
			chatField.OnEndEdit += onEndEdit;
			chatField.gameObject.SetActive(false);
			Rebuild();
		}

		protected void OnDisable()
		{
			gameState.chat.OnMessage -= onMessage;
			gameState.chat.OnOtherChange -= onOtherChange;
			chatAction.action.RemoveCallback(onChatInput);
			chatField.OnEndEdit -= onEndEdit;
		}

		// While the field is open, every chat and log line is kept visible for displayAllMessagesAfterChatDuration more.
		protected void Update()
		{
			if (!chatField.gameObject.activeSelf)
			{
				return;
			}
			for (int i = 0; i < messages.Count; i++)
			{
				messages[i].Display(displayAllMessagesAfterChatDuration);
			}
			List<LogMessage> logMessages = logInterface.messages;
			for (int i = 0; i < logMessages.Count; i++)
			{
				logMessages[i].Display(displayAllMessagesAfterChatDuration);
			}
		}

		private void OnEndEditChat()
		{
			StopChat(false);
		}

		private void InputChat(InputAction.CallbackContext context)
		{
			if (!context.performed)
			{
				return;
			}
			if (!chatField.gameObject.activeSelf)
			{
				StartChat();
			}
			else
			{
				StopChat(true);
			}
		}

		private void StartChat()
		{
			chatField.gameObject.SetActive(true);
			background.SetActive(true);
			chatField.Clear();
			chatField.Select();
			disabledInputs.Add(inputActionMaps.StartDisable(inputActionMaps.Camera));
			disabledInputs.Add(inputActionMaps.StartDisable(inputActionMaps.Building));
		}

		private void StopChat(bool send)
		{
			if (send && chatField.gameObject.activeSelf && !string.IsNullOrWhiteSpace(chatField.Text))
			{
				Player.LocalPlayer.Chat(chatField.Text);
			}
			chatField.gameObject.SetActive(false);
			background.SetActive(false);
			for (int i = 0; i < disabledInputs.Count; i++)
			{
				disabledInputs[i].Stop();
			}
			disabledInputs.Clear();
		}
	}
}
