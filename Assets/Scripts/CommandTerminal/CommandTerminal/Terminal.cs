using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

namespace CommandTerminal
{
	/// <summary>
	/// IMGUI developer console sliding down from the top: ToggleHotkey opens the small size, ToggleFullHotkey the full
	/// size. While it is open the game's input actions are disabled. Unity log messages are mirrored into it.
	/// </summary>
	public class Terminal : MonoBehaviour
	{
		private const int WINDOW_ID = 88;

		private const string COMMAND_TEXT_FIELD = "command_text_field";

		[SerializeField]
		[Range(0f, 1f)]
		[Header("Window")]
		private float MaxHeight;

		[SerializeField]
		[Range(0f, 1f)]
		private float SmallTerminalRatio;

		[Range(100f, 1000f)]
		[SerializeField]
		private float ToggleSpeed;

		[SerializeField]
		private string ToggleHotkey;

		[SerializeField]
		private string ToggleFullHotkey;

		[SerializeField]
		private int BufferSize;

		[SerializeField]
		[Header("Input")]
		private Font ConsoleFont;

		[SerializeField]
		private string InputCaret;

		[SerializeField]
		private bool ShowGUIButtons;

		[SerializeField]
		private bool RightAlignButtons;

		[SerializeField]
		private InputActionAsset actions;

		[Header("Theme")]
		[Range(0f, 1f)]
		[SerializeField]
		private float InputContrast;

		[SerializeField]
		private Color BackgroundColor;

		[SerializeField]
		private Color ForegroundColor;

		[SerializeField]
		private Color ShellColor;

		[SerializeField]
		private Color InputColor;

		[SerializeField]
		private Color WarningColor;

		[SerializeField]
		private Color ErrorColor;

		private TerminalState state;

		private bool input_fix;

		private bool move_cursor;

		private bool initial_open;

		private Rect window;

		private float current_open_t;

		private float open_target;

		private float real_window_size;

		private string command_text;

		private string cached_command_text;

		private Vector2 scroll_position;

		private GUIStyle window_style;

		private GUIStyle label_style;

		private GUIStyle input_style;

		[HideInInspector]
		public Texture2D backgroundTexture;

		// Rebuild: cached delegates and key events (the original built them on every OnGUI call).
		private Application.LogCallback logHandler;

		private GUI.WindowFunction drawConsole;

		private Event toggleEvent;

		private Event toggleFullEvent;

		private Event escapeEvent;

		private Event returnEvent;

		private Event upEvent;

		private Event downEvent;

		private Event tabEvent;

		public static CommandLog Buffer { get; private set; }

		public static CommandShell Shell { get; private set; }

		public static CommandHistory History { get; private set; }

		public static CommandAutocomplete Autocomplete { get; private set; }

		public static bool IssuedError => Shell.IssuedErrorMessage != null;

		public bool IsClosed => state == TerminalState.Close && Mathf.Approximately(current_open_t, open_target);

		public static void Log(string format, params object[] message)
		{
			Log(TerminalLogType.ShellMessage, format, message);
		}

		public static void Log(TerminalLogType type, string format, params object[] message)
		{
			Buffer.HandleLog(string.Format(format, message), type);
		}

		public void SetState(TerminalState new_state)
		{
			input_fix = true;
			cached_command_text = command_text;
			command_text = "";
			switch (new_state)
			{
				case TerminalState.Close:
					open_target = 0f;
					break;
				case TerminalState.OpenSmall:
					open_target = Screen.height * MaxHeight * SmallTerminalRatio;
					if (current_open_t > open_target)
					{
						// From the full size, the small toggle closes the console. Rebuild: the game input is enabled
						// again here too (the original left it disabled until the next close).
						open_target = 0f;
						state = TerminalState.Close;
						if (actions != null)
						{
							actions.Enable();
						}
						return;
					}
					real_window_size = open_target;
					scroll_position.y = int.MaxValue;
					break;
				default:
					real_window_size = Screen.height * MaxHeight;
					open_target = real_window_size;
					break;
			}
			if (actions != null)
			{
				if (new_state == TerminalState.Close)
				{
					actions.Enable();
				}
				else
				{
					actions.Disable();
				}
			}
			state = new_state;
		}

		public void ToggleState(TerminalState new_state)
		{
			SetState(state == new_state ? TerminalState.Close : new_state);
		}

		private void OnEnable()
		{
			Buffer ??= new CommandLog(BufferSize);
			Shell ??= new CommandShell();
			History ??= new CommandHistory();
			Autocomplete ??= new CommandAutocomplete();
			Application.logMessageReceived += logHandler ??= HandleUnityLog;
		}

		private void OnDisable()
		{
			Application.logMessageReceived -= logHandler;
		}

		private void Start()
		{
			if (ConsoleFont == null)
			{
				ConsoleFont = Font.CreateDynamicFontFromOSFont("Courier New", 16);
				Debug.LogWarning("Command Console Warning: Please assign a font.");
			}
			command_text = "";
			cached_command_text = command_text;
			Assert.AreNotEqual(ToggleHotkey.ToLowerInvariant(), "return", "Return is not a valid ToggleHotkey");
			toggleEvent = Event.KeyboardEvent(ToggleHotkey);
			toggleFullEvent = Event.KeyboardEvent(ToggleFullHotkey);
			escapeEvent = Event.KeyboardEvent("escape");
			returnEvent = Event.KeyboardEvent("return");
			upEvent = Event.KeyboardEvent("up");
			downEvent = Event.KeyboardEvent("down");
			tabEvent = Event.KeyboardEvent("tab");
			drawConsole = DrawConsole;
			SetupWindow();
			SetupInput();
			SetupLabels();
			Shell.RegisterCommands();
			if (IssuedError)
			{
				Log(TerminalLogType.Error, "Error: {0}", Shell.IssuedErrorMessage);
			}
			foreach (KeyValuePair<string, CommandInfo> command in Shell.Commands)
			{
				Autocomplete.Register(command.Key);
			}
		}

		private void OnGUI()
		{
			if (toggleEvent == null)
			{
				return;
			}
			Event current = Event.current;
			if (current.Equals(toggleEvent))
			{
				SetState(TerminalState.OpenSmall);
				initial_open = true;
				current.Use();
			}
			else if (current.Equals(toggleFullEvent))
			{
				SetState(TerminalState.OpenFull);
				initial_open = true;
				current.Use();
			}
			if (ShowGUIButtons)
			{
				DrawGUIButtons();
			}
			if (IsClosed)
			{
				return;
			}
			HandleOpenness();
			window = GUILayout.Window(WINDOW_ID, window, drawConsole, "", window_style);
		}

		private void SetupWindow()
		{
			real_window_size = Screen.height * MaxHeight / 3f;
			window = new Rect(0f, current_open_t - real_window_size, Screen.width, real_window_size);
			backgroundTexture = new Texture2D(1, 1);
			backgroundTexture.SetPixel(0, 0, BackgroundColor);
			backgroundTexture.Apply();
			DontDestroyOnLoad(backgroundTexture);
			window_style = new GUIStyle();
			window_style.normal.background = backgroundTexture;
			window_style.padding = new RectOffset(4, 4, 4, 4);
			window_style.normal.textColor = GuiColor(ForegroundColor);
			window_style.font = ConsoleFont;
		}

		private void SetupLabels()
		{
			label_style = new GUIStyle();
			label_style.font = ConsoleFont;
			label_style.normal.textColor = GuiColor(ForegroundColor);
			label_style.wordWrap = true;
		}

		private void SetupInput()
		{
			input_style = new GUIStyle();
			input_style.padding = new RectOffset(4, 4, 4, 4);
			input_style.font = ConsoleFont;
			// Rebuild: at least one font line plus padding. When the line was taller than the space inside the field, the text field
			// scrolled its text up to keep the caret visible (commands sat higher than the ">" after Up/Tab).
			input_style.fixedHeight = Mathf.Max(ConsoleFont.fontSize * 1.6f, Mathf.Ceil(input_style.lineHeight) + input_style.padding.vertical + 2f);
			input_style.normal.textColor = GuiColor(InputColor);
			Color dark_background = new Color(BackgroundColor.r - InputContrast, BackgroundColor.g - InputContrast, BackgroundColor.b - InputContrast, 0.5f);
			Texture2D input_background_texture = new Texture2D(1, 1);
			input_background_texture.SetPixel(0, 0, dark_background);
			input_background_texture.Apply();
			input_style.normal.background = input_background_texture;
		}

		private void DrawConsole(int Window2D)
		{
			GUILayout.BeginVertical();
			scroll_position = GUILayout.BeginScrollView(scroll_position, false, false, GUIStyle.none, GUIStyle.none);
			GUILayout.FlexibleSpace();
			DrawLogs();
			GUILayout.EndScrollView();
			Event current = Event.current;
			bool used = true;
			if (current.Equals(escapeEvent))
			{
				SetState(TerminalState.Close);
			}
			else if (current.Equals(returnEvent))
			{
				EnterCommand();
			}
			else if (current.Equals(upEvent))
			{
				command_text = History.Previous();
				move_cursor = true;
			}
			else if (current.Equals(downEvent))
			{
				command_text = History.Next();
				move_cursor = true;
			}
			else if (current.Equals(toggleEvent))
			{
				ToggleState(TerminalState.OpenSmall);
			}
			else if (current.Equals(toggleFullEvent))
			{
				ToggleState(TerminalState.OpenFull);
			}
			else if (current.Equals(tabEvent))
			{
				CompleteCommand();
				move_cursor = true;
			}
			else
			{
				used = false;
			}
			if (used)
			{
				current.Use();
			}
			GUILayout.BeginHorizontal();
			if (InputCaret != "")
			{
				GUILayout.Label(InputCaret, input_style, GUILayout.Width(ConsoleFont.fontSize));
			}
			GUI.SetNextControlName(COMMAND_TEXT_FIELD);
			// Rebuild: no "input_fix" here. The open-source CommandTerminal drops the first typed character after opening
			// (meant for a backquote hotkey); the original game did not have that step, and with F1 it ate the first letter.
			command_text = GUILayout.TextField(command_text, input_style);
			if (move_cursor && current.type == EventType.Repaint)
			{
				// After the field has taken the new text (the original moved the caret before drawing the field, which
				// made the line jump on Up/Tab).
				move_cursor = false;
				CursorToEnd();
			}
			if (initial_open)
			{
				GUI.FocusControl(COMMAND_TEXT_FIELD);
				initial_open = false;
			}
			if (ShowGUIButtons && GUILayout.Button("| run", input_style, GUILayout.Width(Screen.width / 10)))
			{
				EnterCommand();
			}
			GUILayout.EndHorizontal();
			GUILayout.EndVertical();
		}

		private void DrawLogs()
		{
			List<LogItem> logs = Buffer.Logs;
			for (int i = 0; i < logs.Count; i++)
			{
				LogItem log = logs[i];
				label_style.normal.textColor = GuiColor(GetLogColor(log.type));
				GUILayout.Label(log.message, label_style);
			}
		}

		private void DrawGUIButtons()
		{
			int size = ConsoleFont.fontSize;
			float x_position = RightAlignButtons ? Screen.width - 7 * size : 0f;
			GUILayout.BeginArea(new Rect(x_position, current_open_t, 7 * size, size * 2));
			GUILayout.BeginHorizontal();
			if (GUILayout.Button("Small", window_style))
			{
				ToggleState(TerminalState.OpenSmall);
			}
			else if (GUILayout.Button("Full", window_style))
			{
				ToggleState(TerminalState.OpenFull);
			}
			GUILayout.EndHorizontal();
			GUILayout.EndArea();
		}

		private void HandleOpenness()
		{
			float dt = ToggleSpeed * Time.deltaTime;
			if (current_open_t < open_target)
			{
				current_open_t += dt;
				if (current_open_t > open_target)
				{
					current_open_t = open_target;
				}
			}
			else if (current_open_t > open_target)
			{
				current_open_t -= dt;
				if (current_open_t < open_target)
				{
					current_open_t = open_target;
				}
			}
			else
			{
				return;
			}
			window = new Rect(0f, current_open_t - real_window_size, Screen.width, real_window_size);
		}

		private void EnterCommand()
		{
			Log(TerminalLogType.Input, "{0}", command_text);
			Shell.RunCommand(command_text);
			History.Push(command_text);
			if (IssuedError)
			{
				Log(TerminalLogType.Error, "Error: {0}", Shell.IssuedErrorMessage);
			}
			command_text = "";
			scroll_position.y = int.MaxValue;
		}

		private void CompleteCommand()
		{
			string head_text = command_text;
			string[] completion_buffer = Autocomplete.Complete(ref head_text);
			int completion_length = completion_buffer.Length;
			if (completion_length == 1)
			{
				command_text = head_text + completion_buffer[0];
			}
			else if (completion_length > 1)
			{
				Log(string.Join("    ", completion_buffer));
				scroll_position.y = int.MaxValue;
			}
		}

		private void CursorToEnd()
		{
			if (GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) is TextEditor editor)
			{
				editor.text = command_text;
				editor.MoveTextEnd();
				// Single line: never scrolled vertically.
				editor.scrollOffset = new Vector2(editor.scrollOffset.x, 0f);
			}
		}

		private void HandleUnityLog(string message, string stack_trace, LogType type)
		{
			Buffer.HandleLog(message, stack_trace, (TerminalLogType)type);
			scroll_position.y = int.MaxValue;
		}

		// Rebuild: IMGUI text in this URP setup is drawn with its colour linearised into a non-sRGB back buffer, so the
		// serialized (sRGB) colours came out much darker (green 99,199,77 showed as 31,145,18). Pre-correct them.
		private static Color GuiColor(Color c)
		{
			return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.gamma : c;
		}

		private Color GetLogColor(TerminalLogType type)
		{
			switch (type)
			{
				case TerminalLogType.Message:
					return ForegroundColor;
				case TerminalLogType.Warning:
					return WarningColor;
				case TerminalLogType.Input:
					return InputColor;
				case TerminalLogType.ShellMessage:
					return ShellColor;
				default:
					return ErrorColor;
			}
		}
	}
}
