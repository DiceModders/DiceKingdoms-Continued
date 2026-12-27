using System;
using System.Collections.Generic;
using DiceKingdoms.Network;
using JetBrains.Annotations;
using MLAPI.Messaging;

namespace DiceKingdoms.Game
{
	// Last phase of a turn: runs only when a win is due (WinNow). The host applies it, tells the clients (WinRPC) and
	// ends the game; the sync then never times out. CheckWin is also read by the AI and the interface every turn, so
	// it is allocation-free (loops instead of the original LINQ, same order and results).
	public class WinPhase : TurnPhase<WinData, WinIslandState>
	{
		public struct WinState : IEquatable<WinState>
		{
			public enum Reason
			{
				MILITARY = 0,
				WONDER = 1
			}

			private NetRef<Player> winnerRef;

			public Reason reason;

			public int turn;

			[CanBeNull]
			public Player winner
			{
				get
				{
					return winnerRef?.Value;
				}
				set
				{
					winnerRef = value is null ? null : value.Ref;
				}
			}

			// No winner (everybody lost in the same phase).
			public bool IsDraw => winnerRef is null || winnerRef.Value is null;

			public bool Equals(WinState other)
			{
				return winnerRef == other.winnerRef && reason == other.reason && turn == other.turn;
			}

			public override bool Equals(object obj)
			{
				return obj is WinState other && Equals(other);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(winnerRef, (int)reason, turn);
			}

			public static bool operator ==(WinState left, WinState right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(WinState left, WinState right)
			{
				return !left.Equals(right);
			}
		}

		public const int WONDER_TURN_DELAY = 1;

		// Reused by CheckWinTeam / WonderBuildTurn.
		private readonly List<Team> teamBuffer = new List<Team>();

		private readonly List<int> turnBuffer = new List<int>();

		private RpcMethod<WinState> winRPC;

		public WinState? StateWin { get; private set; }

		// As in the original: a win counts once its turn has come (a wonder win waits one turn).
		private WinState? WinNow()
		{
			WinState? win = CheckWin();
			if (win.HasValue && win.GetValueOrDefault().turn <= GameState.TurnCounter)
			{
				return win;
			}
			return null;
		}

		// As in the original: a one-island game never ends while its owner is in; teams lobby setting -> per team.
		public WinState? CheckWin()
		{
			GameState gameState = GameState;
			GameState.IslandCollection islands = gameState.islands;
			if (islands.Count == 1 && !islands[0].Owner.IsDefeated)
			{
				return null;
			}
			return gameState.LobbySettings.teams.Value ? CheckWinTeam() : CheckWinFFA();
		}

		// As in the original: nobody left -> draw; one left -> military win; else (Wonder Victory on) the island with the
		// most wonders when it has strictly more than the next one, from the turn after its deciding wonder.
		private WinState? CheckWinFFA()
		{
			GameState gameState = GameState;
			GameState.IslandCollection islands = gameState.islands;
			int count = islands.Count;
			int alive = 0;
			Island firstAlive = null;
			for (int i = 0; i < count; i++)
			{
				Island island = islands[i];
				if (!island.Owner.IsDefeated)
				{
					alive++;
					if (firstAlive is null)
					{
						firstAlive = island;
					}
				}
			}
			if (alive == 0)
			{
				return new WinState { winner = null, reason = WinState.Reason.MILITARY, turn = gameState.TurnCounter };
			}
			if (alive == 1)
			{
				return new WinState { winner = firstAlive.Owner, reason = WinState.Reason.MILITARY, turn = gameState.TurnCounter };
			}
			if (!gameState.LobbySettings.wonderVictory.Value)
			{
				return null;
			}
			// OrderByDescending(WonderCount).Take(2): the first island with the most wonders, then the best of the rest.
			int top = -1;
			int topCount = 0;
			for (int i = 0; i < count; i++)
			{
				int wonders = WonderCount(islands[i]);
				if (top < 0 || wonders > topCount)
				{
					top = i;
					topCount = wonders;
				}
			}
			int secondCount = 0;
			bool hasSecond = false;
			for (int i = 0; i < count; i++)
			{
				if (i == top)
				{
					continue;
				}
				int wonders = WonderCount(islands[i]);
				if (!hasSecond || wonders > secondCount)
				{
					secondCount = wonders;
					hasSecond = true;
				}
			}
			if (!hasSecond)
			{
				throw new IndexOutOfRangeException();
			}
			if (topCount <= secondCount)
			{
				return null;
			}
			Island winner = islands[top];
			return new WinState
			{
				winner = winner.Owner,
				reason = WinState.Reason.WONDER,
				turn = WonderBuildTurn(winner, secondCount + 1) + WONDER_TURN_DELAY
			};
		}

		// As in the original: the same per team. The shown winner of a team is its first player still in; a team's wonder
		// count is the best single island of that team.
		private WinState? CheckWinTeam()
		{
			GameState gameState = GameState;
			List<Player> players = gameState.Players;
			Team aliveTeam = null;
			bool severalTeams = false;
			for (int i = 0; i < players.Count; i++)
			{
				Player player = players[i];
				if (player.IsDefeated)
				{
					continue;
				}
				Team team = player.Team;
				if (aliveTeam != team)
				{
					if (aliveTeam != null)
					{
						severalTeams = true;
					}
					aliveTeam = team;
				}
			}
			if (aliveTeam == null)
			{
				return new WinState { winner = null, reason = WinState.Reason.MILITARY, turn = gameState.TurnCounter };
			}
			if (!severalTeams)
			{
				Player first = null;
				for (int i = 0; i < players.Count; i++)
				{
					Player player = players[i];
					if (!player.IsDefeated && player.Team == aliveTeam)
					{
						first = player;
						break;
					}
				}
				return new WinState { winner = first, reason = WinState.Reason.MILITARY, turn = gameState.TurnCounter };
			}
			if (!gameState.LobbySettings.wonderVictory.Value)
			{
				return null;
			}
			// players.Select(Team).Distinct().OrderByDescending(MaxWonderCount).Take(2).
			List<Team> teams = teamBuffer;
			teams.Clear();
			for (int i = 0; i < players.Count; i++)
			{
				Team team = players[i].Team;
				if (!teams.Contains(team))
				{
					teams.Add(team);
				}
			}
			int top = -1;
			int topCount = 0;
			for (int i = 0; i < teams.Count; i++)
			{
				int wonders = MaxWonderCount(teams[i]);
				if (top < 0 || wonders > topCount)
				{
					top = i;
					topCount = wonders;
				}
			}
			int secondCount = 0;
			bool hasSecond = false;
			for (int i = 0; i < teams.Count; i++)
			{
				if (i == top)
				{
					continue;
				}
				int wonders = MaxWonderCount(teams[i]);
				if (!hasSecond || wonders > secondCount)
				{
					secondCount = wonders;
					hasSecond = true;
				}
			}
			if (!hasSecond)
			{
				throw new IndexOutOfRangeException();
			}
			if (topCount <= secondCount)
			{
				return null;
			}
			Team winnerTeam = teams[top];
			return new WinState
			{
				winner = MaxWonderPlayer(winnerTeam),
				reason = WinState.Reason.WONDER,
				turn = MinWonderBuildTurn(winnerTeam, secondCount + 1) + WONDER_TURN_DELAY
			};
		}

		// Clients: the host's win.
		[ClientRPC]
		private void WinRPC(WinState winState)
		{
			if (!IsServer)
			{
				Win(winState);
			}
		}

		// As in the original: the host tells everyone first; then the state is stored, the game ends and the sync phase
		// never times out.
		private void Win(WinState winState)
		{
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(winRPC ??= WinRPC, winState);
			}
			StateWin = winState;
			GameState.EndGame();
			timeLimitSync = float.PositiveInfinity;
		}

		private int MaxWonderCount(Team team)
		{
			int best = 0;
			foreach (Island island in GameState.islands)
			{
				if (island.Owner.Team == team)
				{
					best = Math.Max(WonderCount(island), best);
				}
			}
			return best;
		}

		[CanBeNull]
		private Player MaxWonderPlayer(Team team)
		{
			int best = 0;
			Player player = null;
			foreach (Island island in GameState.islands)
			{
				if (island.Owner.Team == team)
				{
					int wonders = WonderCount(island);
					if (best < wonders)
					{
						best = wonders;
						player = island.Owner;
					}
				}
			}
			return player;
		}

		private static int WonderCount(Island island)
		{
			return island.grid.WonderCount;
		}

		// The turn the island had its count-th wonder (count-th lowest turnBuilt; all of them when it has fewer).
		private int WonderBuildTurn(Island island, int count)
		{
			List<int> turns = turnBuffer;
			turns.Clear();
			foreach (Building building in island.grid.Buildings)
			{
				if (building.type is BuildingTypeWonder)
				{
					turns.Add(building.turnBuilt);
				}
			}
			int taken = Math.Min(count, turns.Count);
			if (taken <= 0)
			{
				throw new InvalidOperationException("Sequence contains no elements");
			}
			turns.Sort();
			return turns[taken - 1];
		}

		private int MinWonderBuildTurn(Team team, int count)
		{
			bool any = false;
			int best = 0;
			foreach (Island island in GameState.islands)
			{
				if (island.Owner.Team == team && WonderCount(island) >= count)
				{
					int turn = WonderBuildTurn(island, count);
					if (!any || turn < best)
					{
						best = turn;
						any = true;
					}
				}
			}
			if (!any)
			{
				throw new InvalidOperationException("Sequence contains no elements");
			}
			return best;
		}

		// As in the original: the win phase only runs when someone wins now.
		public override bool ShouldSkip()
		{
			return base.ShouldSkip() || !WinNow().HasValue;
		}

		// As in the original: a current win is applied first, then the normal phase enter (sets GameState.TurnPhase).
		public override void Enter(bool restore = false)
		{
			WinState? now = WinNow();
			if (now.HasValue)
			{
				Win(now.Value);
			}
			base.Enter(restore);
		}

		public override void Reset()
		{
		}

		protected override void ApplyChanges(Action done)
		{
			done();
		}
	}
}
