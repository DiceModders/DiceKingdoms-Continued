using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// Host: every island's grid and statistics after every sync, keyed by (player index, turn, phase index), for the whole match.
	// Used by Restore (host migration: the newest (turn, phase) for which EVERY player has both parts) and by the built-in Revive.
	// Same rules as the original: storing remembers the highest turn and phase; a snapshot is complete when every player
	// has the grid AND the statistics (list in player order, else null); the search goes from the newest (turn, phase)
	// down (turn maxTurn..0, phase maxPhase..-1) and takes the first complete one, else null. GetStatistics throws when
	// the entry is missing.
	public class SnapshotStore : MonoBehaviour
	{
		public readonly struct Key : IEquatable<Key>
		{
			public int Player { get; }

			public int Turn { get; }

			public int Phase { get; }

			public Key(int player, int turn, int phase)
			{
				Player = player;
				Turn = turn;
				Phase = phase;
			}

			public bool Equals(Key other)
			{
				return Player == other.Player && Turn == other.Turn && Phase == other.Phase;
			}

			public override bool Equals(object obj)
			{
				return obj is Key other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Player, Turn, Phase);
			}

			public static bool operator ==(Key left, Key right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(Key left, Key right)
			{
				return !left.Equals(right);
			}

			public override string ToString()
			{
				return $"(Player={Player}, Turn={Turn}, Phase={Phase})";
			}
		}

		public readonly struct Snapshot
		{
			public int Turn { get; }

			public int Phase { get; }

			public IReadOnlyList<(IslandGrid.SyncData, Statistics.SyncData)> Data { get; }

			public Snapshot(int turn, int phase, IReadOnlyList<(IslandGrid.SyncData, Statistics.SyncData)> data)
			{
				Turn = turn;
				Phase = phase;
				Data = data;
			}
		}

		private int playerCount;

		private int maxTurn = -1;

		private int maxPhase = -1;

		private readonly Dictionary<Key, IslandGrid.SyncData> gridStore = new Dictionary<Key, IslandGrid.SyncData>();

		private readonly Dictionary<Key, Statistics.SyncData> statisticsStore = new Dictionary<Key, Statistics.SyncData>();

		// Rebuild: read access for the built-in Revive (the mod read the private dictionaries through interop).
		public int MaxTurn => maxTurn;

		public int MaxPhase => maxPhase;

		public bool TryGetGrid(Key key, out IslandGrid.SyncData data) => gridStore.TryGetValue(key, out data);

		public bool TryGetStatistics(Key key, out Statistics.SyncData data) => statisticsStore.TryGetValue(key, out data);

		public void Init(int playerCount)
		{
			this.playerCount = playerCount;
		}

		private IEnumerable<(int, int)> TurnPhasesDescending()
		{
			for (int turn = maxTurn; turn > -1; turn--)
			{
				for (int phase = maxPhase; phase > -2; phase--)
				{
					yield return (turn, phase);
				}
			}
		}

		private Snapshot? SnapshotIfComplete(int turn, int phase)
		{
			Debug.Assert(playerCount > 0, "Player count not initialized.");
			for (int i = 0; i < playerCount; i++)
			{
				Key key = new Key(i, turn, phase);
				if (!gridStore.ContainsKey(key) || !statisticsStore.ContainsKey(key))
				{
					return null;
				}
			}
			List<(IslandGrid.SyncData, Statistics.SyncData)> data = new List<(IslandGrid.SyncData, Statistics.SyncData)>(playerCount);
			for (int i = 0; i < playerCount; i++)
			{
				Key key = new Key(i, turn, phase);
				data.Add((gridStore[key], statisticsStore[key]));
			}
			return new Snapshot(turn, phase, data);
		}

		public void StoreGrid(Key key, IslandGrid.SyncData data)
		{
			maxTurn = Math.Max(maxTurn, key.Turn);
			maxPhase = Math.Max(maxPhase, key.Phase);
			gridStore[key] = data;
		}

		public void StoreStatistics(Key key, Statistics.SyncData data)
		{
			maxTurn = Math.Max(maxTurn, key.Turn);
			maxPhase = Math.Max(maxPhase, key.Phase);
			statisticsStore[key] = data;
		}

		public Statistics.SyncData GetStatistics(Key key)
		{
			return statisticsStore[key];
		}

		public Snapshot? GetLatestSnapshot()
		{
			foreach ((int turn, int phase) in TurnPhasesDescending())
			{
				Snapshot? snapshot = SnapshotIfComplete(turn, phase);
				if (snapshot.HasValue)
				{
					return snapshot;
				}
			}
			return null;
		}
	}
}
