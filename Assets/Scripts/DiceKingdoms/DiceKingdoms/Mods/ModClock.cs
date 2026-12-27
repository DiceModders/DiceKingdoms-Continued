using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Work at a later real time and a once-a-second tick (Revive 1.0.1 Clock.cs): a hidden object that is active only while something waits or
	/// the tick is set, so nothing runs otherwise.
	/// </summary>
	public sealed class ModClock : MonoBehaviour
	{
		private static ModClock instance;
		private static readonly List<(float at, Action work)> jobs = new List<(float, Action)>();
		private static readonly List<Action> due = new List<Action>();
		private static float nextDue = float.MaxValue;
		private static Action tick;
		private static float nextTick;

		/// <summary>Runs <paramref name="work"/> once, <paramref name="seconds"/> from now (real time).</summary>
		public static void At(float seconds, Action work)
		{
			float at = Time.unscaledTime + seconds;
			jobs.Add((at, work));
			if (at < nextDue) nextDue = at;
			Wake();
		}

		/// <summary>Calls <paramref name="action"/> once a second until set to null.</summary>
		public static void EverySecond(Action action)
		{
			tick = action;
			nextTick = 0f;
			if (action != null) Wake();
		}

		public static void Clear()
		{
			jobs.Clear();
			nextDue = float.MaxValue;
			tick = null;
			if (instance != null) instance.gameObject.SetActive(false);
		}

		private static void Wake()
		{
			if (instance == null)
			{
				GameObject go = new GameObject("Built-in mods clock") { hideFlags = HideFlags.HideAndDontSave };
				DontDestroyOnLoad(go);
				instance = go.AddComponent<ModClock>();
			}
			instance.gameObject.SetActive(true);
		}

		private void Update()
		{
			float now = Time.unscaledTime;
			if (jobs.Count > 0 && now >= nextDue)
			{
				due.Clear();
				nextDue = float.MaxValue;
				for (int i = jobs.Count - 1; i >= 0; i--)
				{
					if (jobs[i].at <= now)
					{
						due.Insert(0, jobs[i].work);
						jobs.RemoveAt(i);
					}
					else if (jobs[i].at < nextDue) nextDue = jobs[i].at;
				}
				for (int i = 0; i < due.Count; i++)
				{
					try { due[i](); }
					catch (Exception e) { Debug.LogError("[Mods] clock: " + e); }
				}
				due.Clear();
			}
			if (tick != null && now >= nextTick)
			{
				nextTick = now + 1f;
				try { tick(); }
				catch (Exception e) { Debug.LogError("[Mods] clock tick: " + e); }
			}
			if (jobs.Count == 0 && tick == null) gameObject.SetActive(false);
		}
	}
}
