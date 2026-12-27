using System.Diagnostics;
using UnityEngine;

namespace DiceKingdoms
{
	/// <summary>
	/// Information lines the original does not write (built-in mods, connection details): only in the editor and in development builds.
	/// A release logs what the original logs, plus the rebuild's own warnings and errors.
	/// </summary>
	public static class DevLog
	{
		[Conditional("DEVELOPMENT_BUILD"), Conditional("UNITY_EDITOR"), HideInCallstack]
		public static void Info(string message)
		{
			UnityEngine.Debug.Log(message);
		}
	}
}
