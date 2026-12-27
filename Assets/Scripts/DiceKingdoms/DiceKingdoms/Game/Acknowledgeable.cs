using System;
using System.Collections.Generic;
using MLAPI;

namespace DiceKingdoms.Game
{
	// Host-side wait for every observing client to acknowledge a pushed state (Player.AcknowledgeRPC).
	public class Acknowledgeable : NetworkedBehaviour
	{
		private static readonly Action NoOp = () => { };

		private readonly HashSet<ulong> waitingAcknowledge = new HashSet<ulong>();

		private readonly List<ulong> observers = new List<ulong>();

		public Action onAcknowledged = NoOp;

		private static HashSet<Acknowledgeable> activeAcknowledgeables = new HashSet<Acknowledgeable>();

		public bool IsAcknowledged()
		{
			return waitingAcknowledge.Count == 0;
		}

		// Wait for every current observer of this object.
		public void Reset()
		{
			waitingAcknowledge.Clear();
			HashSet<ulong>.Enumerator e = NetworkedObject.GetObservers();
			while (e.MoveNext())
			{
				waitingAcknowledge.Add(e.Current);
			}
			activeAcknowledgeables.Add(this);
		}

		public void Clear()
		{
			waitingAcknowledge.Clear();
			observers.Clear();
			onAcknowledged = NoOp;
		}

		private void OnAcknowledged()
		{
			activeAcknowledgeables.Remove(this);
			onAcknowledged();
		}

		// Server, while waiting only: drop clients that stopped observing (disconnects) so the wait can end.
		protected virtual void Update()
		{
			if (!IsServer || waitingAcknowledge.Count == 0)
			{
				return;
			}
			observers.Clear();
			HashSet<ulong>.Enumerator e = NetworkedObject.GetObservers();
			while (e.MoveNext())
			{
				observers.Add(e.Current);
			}
			waitingAcknowledge.IntersectWith(observers);
			if (waitingAcknowledge.Count == 0)
			{
				OnAcknowledged();
			}
		}

		public void Rejoin(ulong observerId)
		{
			if (waitingAcknowledge.Count != 0)
			{
				waitingAcknowledge.Add(observerId);
			}
		}

		public void Acknowledge(ulong observerId)
		{
			if (waitingAcknowledge.Remove(observerId) && waitingAcknowledge.Count == 0)
			{
				OnAcknowledged();
			}
		}

		protected void OnDisable()
		{
			activeAcknowledgeables.Remove(this);
		}

		public static bool IsAwaited(ulong playerId)
		{
			foreach (Acknowledgeable acknowledgeable in activeAcknowledgeables)
			{
				if (acknowledgeable.waitingAcknowledge.Contains(playerId))
				{
					return true;
				}
			}
			return false;
		}
	}
}
