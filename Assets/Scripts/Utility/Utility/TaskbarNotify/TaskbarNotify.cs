#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
#endif

namespace Utility.TaskbarNotify
{
	/// <summary>
	/// Flashes the game's window and taskbar button when something happens while the player is in another program (the lobby opens, the next
	/// phase begins). It flashes until the game is in front again. Windows only.
	/// </summary>
	public static class TaskbarNotify
	{
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
		private struct FLASHWINFO
		{
			public uint cbSize;

			public IntPtr hwnd;

			public uint dwFlags;

			public uint uCount;

			public uint dwTimeout;
		}

		private const uint FLASHW_STOP = 0u;

		// Window title and taskbar button.
		private const uint FLASHW_ALL = 3u;

		private const string UNITY_WINDOW_CLASS = "UnityWndClass";

		private static bool flashing;

		private static IntPtr window;

		public static void NotifyIfUnfocused()
		{
			if (flashing || Application.isFocused)
			{
				return;
			}
			Flash(FLASHW_ALL);
			flashing = true;
			Application.focusChanged += OnFocusChanged;
		}

		private static void OnFocusChanged(bool focused)
		{
			if (!focused)
			{
				return;
			}
			Application.focusChanged -= OnFocusChanged;
			Flash(FLASHW_STOP);
			flashing = false;
		}

		private static void Flash(uint flags)
		{
			if (window == IntPtr.Zero)
			{
				window = FindOwnWindow();
				if (window == IntPtr.Zero)
				{
					return;
				}
			}
			FLASHWINFO info = new FLASHWINFO
			{
				cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
				hwnd = window,
				dwFlags = flags,
				uCount = uint.MaxValue,
				dwTimeout = 0u
			};
			FlashWindowEx(ref info);
		}

		// By process, not by title: another game with the same name may be running.
		private static IntPtr FindOwnWindow()
		{
			uint own = GetCurrentProcessId();
			IntPtr candidate = IntPtr.Zero;
			while ((candidate = FindWindowExW(IntPtr.Zero, candidate, UNITY_WINDOW_CLASS, null)) != IntPtr.Zero)
			{
				GetWindowThreadProcessId(candidate, out uint process);
				if (process == own)
				{
					return candidate;
				}
			}
			return IntPtr.Zero;
		}

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool FlashWindowEx(ref FLASHWINFO info);

		[DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
		private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr childAfter, string className, string windowName);

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

		[DllImport("kernel32.dll")]
		private static extern uint GetCurrentProcessId();
#else
		public static void NotifyIfUnfocused()
		{
		}
#endif
	}
}
