using System;
using System.Collections.Generic;
using System.Globalization;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using DiceKingdoms.Network;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	public enum ReviveStage
	{
		None = 0,
		Vote = 1,
		Spin = 2,
		Fail = 3
	}

	public enum ReviveOutcome
	{
		Out,
		Full,
		NoCulture,
		Fresh
	}

	/// <summary>The host's published vote (<c>v.revive.state</c> = <c>seq|stage|dead|face|seconds|voters|yes|no</c>, Revive 1.0.1 Votes.cs).</summary>
	public sealed class ReviveVoteState
	{
		public int Seq;
		public ReviveStage Stage;
		public ulong Dead;
		public int Face = -1;
		public int Seconds;
		public List<ulong> Voters = new List<ulong>();
		public int Yes, No;

		public string Write()
		{
			CultureInfo inv = CultureInfo.InvariantCulture;
			return string.Join("|", Seq.ToString(inv), ((int)Stage).ToString(inv), Dead.ToString(inv), Face.ToString(inv), Seconds.ToString(inv),
				string.Join(",", Voters), Yes.ToString(inv), No.ToString(inv));
		}

		public static ReviveVoteState Read(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return null;
			string[] p = raw.Split('|');
			if (p.Length < 8) return null;
			CultureInfo inv = CultureInfo.InvariantCulture;
			ReviveVoteState s = new ReviveVoteState();
			if (!int.TryParse(p[0], NumberStyles.Integer, inv, out s.Seq)) return null;
			if (!int.TryParse(p[1], NumberStyles.Integer, inv, out int stage) || stage < 0 || stage > 3) return null;
			s.Stage = (ReviveStage)stage;
			ulong.TryParse(p[2], NumberStyles.Integer, inv, out s.Dead);
			int.TryParse(p[3], NumberStyles.Integer, inv, out s.Face);
			int.TryParse(p[4], NumberStyles.Integer, inv, out s.Seconds);
			foreach (string v in p[5].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
				if (ulong.TryParse(v, NumberStyles.Integer, inv, out ulong id)) s.Voters.Add(id);
			int.TryParse(p[6], NumberStyles.Integer, inv, out s.Yes);
			int.TryParse(p[7], NumberStyles.Integer, inv, out s.No);
			if (s.Face >= ReviveFeature.FaceCount) s.Face = -1;
			return s;
		}
	}

	/// <summary>
	/// Built-in Revive 1.0.1 (DiceKingdoms-Revive\src\Host.cs, Votes.cs, Faces.cs, Snapshots.cs, Rules.cs).
	/// Host-authoritative (host = the GAME host: the local player's InitialOwnerId == GameState.OwnerClientId): it finds human players who lost the
	/// castle, runs one vote at a time over member values (<c>v.revive.state</c> of the host, <c>v.revive.ballot</c> = <c>seq|y</c> / <c>seq|n</c> of
	/// each voter), picks the face with System.Random, and puts a "back" island back at the next Harvest from the game's own snapshots (+ its own
	/// terrain copies) through IslandGrid.ApplySync / Statistics.ApplySync / Recompute / IsDefeated = false / Island.Sync. Log lines through the
	/// game log (host language). Nothing here is lock-step: the island comes back through the game's island sync.
	/// </summary>
	public static class ReviveFeature
	{
		public const string StateKey = "revive.state";
		public const string BallotKey = "revive.ballot";
		public const int FaceCount = 20;
		private const float SpinSeconds = 8f;

		private sealed class Vote
		{
			public int Seq;
			public ulong Dead;
			public List<ulong> Voters = new List<ulong>();
			public readonly Dictionary<ulong, bool> Ballots = new Dictionary<ulong, bool>();
			public bool Open = true;
		}

		private sealed class Terrain
		{
			public GroundTile[] Ground;
			public NatureTile?[] Nature;
		}

		private static KnownRules.ReviveSet rules;
		private static bool installed;
		private static ReviveOutcome[] faces;
		private static string facesFor;

		// host
		private static readonly Queue<ulong> waiting = new Queue<ulong>();
		private static readonly HashSet<ulong> down = new HashSet<ulong>();
		private static readonly Dictionary<ulong, int> losses = new Dictionary<ulong, int>();
		private static readonly Dictionary<ulong, ReviveOutcome> comeback = new Dictionary<ulong, ReviveOutcome>();
		private static readonly System.Random rng = new System.Random();
		private static readonly Dictionary<ulong, Terrain> latest = new Dictionary<ulong, Terrain>();
		private static readonly Dictionary<ulong, Terrain> start = new Dictionary<ulong, Terrain>();
		private static Vote vote;
		private static bool busy;
		private static int seq;
		private static bool startTaken;
		private static bool fixingSum;

		// every computer
		private static readonly Dictionary<int, bool> mine = new Dictionary<int, bool>();
		private static float receivedAt;

		public static KnownRules.ReviveSet Rules => rules;

		/// <summary>Rules.On: the feature's switch and the frozen rule.</summary>
		public static bool On => rules != null && ModFeatures.Revive.IsOn && rules.On.Value;

		public static int Times => rules != null ? rules.Times.Value : 1;
		public static int FullPercent => rules != null ? rules.Full.Value : 15;
		public static int NoCulturePercent => rules != null ? rules.NoCulture.Value : 15;
		public static int FreshPercent => rules != null ? rules.Fresh.Value : 20;
		public static int Seconds => rules != null ? rules.Seconds.Value : 60;

		/// <summary>The last state the host published in this match, or null.</summary>
		public static ReviveVoteState Current { get; private set; }

		/// <summary>A new vote, or a vote changed its stage.</summary>
		public static event Action Changed;

		/// <summary>Somebody's ballot changed while a vote is open.</summary>
		public static event Action BallotsChanged;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.Revive, "revive");
			rules = KnownRules.RegisterRevive();
			rules.Full.Changed += _ => KeepSum(rules.Full);
			rules.NoCulture.Changed += _ => KeepSum(rules.NoCulture);
			rules.Fresh.Changed += _ => KeepSum(rules.Fresh);
			ModLobby.Changed += () => KeepSum(null);
			// Votes.Install (registered first in the mod: its handlers run before the host's)
			ModMatch.Started += ClearVotes;
			ModMatch.Ended += ClearVotes;
			ModMatch.GameOver += ClearVotes;
			ModMatch.Rejoined += ReadHost;
			PlayerValues.Changed += OnValuesVotes;
			// Host.Install
			ModMatch.Started += Reset;
			ModMatch.Ended += Reset;
			ModMatch.GameOver += Stop;
			ModMatch.PhaseEntered += OnPhase;
			PlayerValues.Changed += OnValuesHost;
			ModLobby.Changed += Recheck;
			ReviveUi.Install();
			ModFeatures.Revive.MarkAvailable();
		}

		private static string T(string key, params object[] values) => BuiltInTexts.T(BuiltInMods.Revive, key, values);

		// ------------------------------------------------------------------ rules: the three chances at most 100 % (host, lobby)

		private static void KeepSum(LobbyRule<int> changed)
		{
			if (fixingSum || rules == null || !rules.Full.Editable) return;
			int over = rules.Full.Live + rules.NoCulture.Live + rules.Fresh.Live - 100;
			if (over <= 0) return;
			fixingSum = true;
			try
			{
				LobbyRule<int>[] order = changed != null ? new[] { changed } : new[] { rules.Fresh, rules.NoCulture, rules.Full };
				foreach (LobbyRule<int> r in order)
				{
					int cut = Math.Min(over, r.Live);
					if (cut > 0 && r.TrySet(r.Live - cut)) over -= cut;
					if (over <= 0) break;
				}
			}
			catch (Exception e) { Debug.LogError("[Mods] revive (chances): " + e.Message); }
			finally { fixingSum = false; }
		}

		// ------------------------------------------------------------------ faces (Faces.cs)

		public static ReviveOutcome[] Faces
		{
			get
			{
				int f = FullPercent, n = NoCulturePercent, s = FreshPercent;
				string key = f + "|" + n + "|" + s;
				if (faces != null && key == facesFor) return faces;
				facesFor = key;
				return faces = Build(f / 5, n / 5, s / 5);
			}
		}

		public static ReviveOutcome[] Build(int full, int noCulture, int fresh)
		{
			int[] counts = { Math.Max(0, full), Math.Max(0, noCulture), Math.Max(0, fresh) };
			int[] order = { 1, 0 };
			while (counts[0] + counts[1] + counts[2] > FaceCount)
			{
				int big = 2; // ties: fresh, without culture, full give back first
				foreach (int c in order)
					if (counts[c] > counts[big]) big = c;
				counts[big]--;
			}
			int rest = FaceCount - counts[0] - counts[1] - counts[2];
			List<(double pos, int order, ReviveOutcome what)> items = new List<(double, int, ReviveOutcome)>(FaceCount);
			void Spread(int count, double offset, int ord, ReviveOutcome what)
			{
				for (int k = 0; k < count; k++) items.Add((((k + 0.5) * FaceCount / count + offset) % FaceCount, ord, what));
			}
			Spread(counts[0], 0.0, 0, ReviveOutcome.Full);
			Spread(counts[1], FaceCount / 2.0 + 0.6, 1, ReviveOutcome.NoCulture);
			Spread(counts[2], FaceCount / 4.0 + 0.3, 2, ReviveOutcome.Fresh);
			Spread(rest, 0.5, 3, ReviveOutcome.Out);
			items.Sort((a, b) => a.pos != b.pos ? a.pos.CompareTo(b.pos) : a.order.CompareTo(b.order));
			ReviveOutcome[] result = new ReviveOutcome[FaceCount];
			for (int i = 0; i < FaceCount; i++) result[i] = items[i].what;
			return result;
		}

		public static int Percent(ReviveOutcome kind)
		{
			int n = 0;
			ReviveOutcome[] f = Faces;
			for (int i = 0; i < f.Length; i++)
				if (f[i] == kind) n++;
			return n * 100 / FaceCount;
		}

		// ------------------------------------------------------------------ players

		private static GameState Game => ModMatch.Game;

		/// <summary>The local player hosts the match (never an AI): MatchPlayer.IsHost of ModCore.</summary>
		public static bool IsHost => IsGameHost(Player.LocalPlayer);

		private static bool IsGameHost(Player p)
		{
			GameState gs = Game;
			return p != null && gs != null && !p.IsAI && p.InitialOwnerId == gs.OwnerClientId;
		}

		private static List<Player> Players => Game != null ? Game.Players : null;

		public static Player Find(ulong id)
		{
			List<Player> list = Players;
			if (list == null) return null;
			for (int i = 0; i < list.Count; i++)
				if (list[i] != null && list[i].InitialOwnerId == id) return list[i];
			return null;
		}

		private static ulong HostId
		{
			get
			{
				List<Player> list = Players;
				if (list == null) return 0;
				for (int i = 0; i < list.Count; i++)
					if (list[i] != null && IsGameHost(list[i])) return list[i].InitialOwnerId;
				return 0;
			}
		}

		public static ulong LocalId => Player.LocalPlayer != null ? Player.LocalPlayer.InitialOwnerId : 0UL;

		// ------------------------------------------------------------------ votes (every computer)

		private static void ClearVotes()
		{
			Current = null;
			mine.Clear();
			if (ModLobby.InLobby) PlayerValues.Set(BallotKey, string.Empty);
			Raise(Changed);
		}

		private static void Raise(Action handler) => ModEvents.Raise(handler, "Revive window");

		private static void OnValuesVotes(ulong steamId)
		{
			if (!On || !ModLobby.MatchRunning) return;
			if (steamId == HostId && !IsHost) ReadHost();
			if (Current != null && Current.Stage == ReviveStage.Vote) Raise(BallotsChanged);
		}

		private static void ReadHost()
		{
			if (!On || IsHost) return;
			ReviveVoteState s = ReviveVoteState.Read(PlayerValues.Get(HostId, StateKey));
			if (s != null) Apply(s);
		}

		private static void Apply(ReviveVoteState s)
		{
			if (s == null) return;
			if (Current != null && Current.Seq == s.Seq && Current.Stage == s.Stage) return;
			Current = s;
			receivedAt = Time.unscaledTime;
			Raise(Changed);
		}

		public static int SecondsLeft => Current == null ? 0 : Math.Max(0, (int)Math.Ceiling(Current.Seconds - (Time.unscaledTime - receivedAt)));

		public static float Age => Time.unscaledTime - receivedAt;

		public static bool CanVote
		{
			get
			{
				ReviveVoteState s = Current;
				return s != null && s.Stage == ReviveStage.Vote && s.Voters.Contains(LocalId) && !mine.ContainsKey(s.Seq) && SecondsLeft > 0;
			}
		}

		public static bool? MyBallot => Current != null && mine.TryGetValue(Current.Seq, out bool yes) ? yes : (bool?)null;

		public static bool? BallotOf(ulong id)
		{
			ReviveVoteState s = Current;
			if (s == null) return null;
			if (id == LocalId && mine.TryGetValue(s.Seq, out bool my)) return my;
			string raw = PlayerValues.Get(id, BallotKey);
			if (string.IsNullOrEmpty(raw)) return null;
			string[] p = raw.Split('|');
			if (p.Length < 2 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n != s.Seq) return null;
			return p[1] == "y" ? true : p[1] == "n" ? false : (bool?)null;
		}

		public static (int yes, int no) Count()
		{
			int yes = 0, no = 0;
			if (Current == null) return (0, 0);
			foreach (ulong id in Current.Voters)
			{
				bool? b = BallotOf(id);
				if (b == true) yes++;
				else if (b == false) no++;
			}
			return (yes, no);
		}

		public static void Cast(bool yes)
		{
			if (!CanVote) return;
			int n = Current.Seq;
			mine[n] = yes;
			PlayerValues.Set(BallotKey, n.ToString(CultureInfo.InvariantCulture) + "|" + (yes ? "y" : "n"));
			if (IsHost) Receive(LocalId, n, yes);
			Raise(BallotsChanged);
		}

		// ------------------------------------------------------------------ host: phases

		private static void Reset()
		{
			waiting.Clear();
			down.Clear();
			losses.Clear();
			comeback.Clear();
			// vote numbers start somewhere new in every match: ballots of an earlier match stay in the Steam lobby
			vote = null;
			busy = false;
			seq = rng.Next(1, 1_000_000) * 100;
			startTaken = false;
			latest.Clear();
			start.Clear();
			ModClock.Clear();
			if (IsHost && ModLobby.InLobby) PlayerValues.Set(StateKey, new ReviveVoteState().Write());
		}

		private static void Stop()
		{
			waiting.Clear();
			comeback.Clear();
			if (vote != null) vote.Open = false;
			ModClock.Clear();
		}

		private static void OnPhase(MatchPhase phase)
		{
			if (!On || !IsHost || !ModLobby.MatchRunning) return;
			try
			{
				if (phase == MatchPhase.Harvest) PutBack();
				FindLosses();
				bool first = phase == MatchPhase.Harvest && !startTaken;
				List<Player> list = Players;
				for (int i = 0; list != null && i < list.Count; i++)
				{
					Player p = list[i];
					if (p != null && !p.IsAI && !p.IsDefeated && HasCastle(p.Island != null ? p.Island.grid : null)) Take(p, first);
				}
				if (first) startTaken = true;
				if (!busy) Next();
			}
			catch (Exception e) { Debug.LogError("[Mods] revive (phase): " + e); }
		}

		private static void FindLosses()
		{
			List<Player> list = Players;
			for (int i = 0; list != null && i < list.Count; i++)
			{
				Player p = list[i];
				if (p == null || p.IsAI || !p.IsDefeated || down.Contains(p.InitialOwnerId)) continue;
				if (HasCastle(p.Island != null ? p.Island.grid : null)) continue; // gave up with the castle standing
				down.Add(p.InitialOwnerId);
				int n = losses.TryGetValue(p.InitialOwnerId, out int had) ? had + 1 : 1;
				losses[p.InitialOwnerId] = n;
				DevLog.Info($"[Mods] revive turn {ModMatch.Turn}: {p.UserName} lost the castle ({n}. time)");
				if (n > Times)
				{
					Post("log.noMore", p);
					continue;
				}
				waiting.Enqueue(p.InitialOwnerId);
			}
		}

		private static void PutBack()
		{
			if (comeback.Count == 0) return;
			List<KeyValuePair<ulong, ReviveOutcome>> list = new List<KeyValuePair<ulong, ReviveOutcome>>(comeback);
			foreach (KeyValuePair<ulong, ReviveOutcome> entry in list)
			{
				comeback.Remove(entry.Key);
				Player p = Find(entry.Key);
				if (p == null || !p.IsDefeated) continue;
				bool ok;
				string why;
				try { ok = Restore(p, entry.Value, out why); }
				catch (Exception e)
				{
					ok = false;
					why = e.Message;
					Debug.LogError("[Mods] revive: " + e);
				}
				if (ok)
				{
					down.Remove(entry.Key);
					Post("log.back", p);
				}
				else
				{
					Debug.LogWarning($"[Mods] revive: {p.UserName} could not be put back: {why}");
					Post("log.backFailed", p);
				}
			}
		}

		// ------------------------------------------------------------------ host: votes

		private static void Next()
		{
			while (waiting.Count > 0)
			{
				Player p = Find(waiting.Dequeue());
				if (p == null || !p.IsDefeated) continue;
				if (Sides() < 2)
				{
					DevLog.Info("[Mods] revive: the match is decided, no vote for " + p.UserName);
					continue;
				}
				List<ulong> voters = new List<ulong>();
				List<Player> list = Players;
				for (int i = 0; i < list.Count; i++)
				{
					Player v = list[i];
					if (v != null && !v.IsAI && !v.IsDefeated && v.IsConnected && v.InitialOwnerId != p.InitialOwnerId) voters.Add(v.InitialOwnerId);
				}
				if (voters.Count == 0)
				{
					Post("log.noVoters", p);
					continue;
				}
				Begin(p, voters);
				return;
			}
		}

		private static int Sides()
		{
			List<Player> list = Players;
			GameState gs = Game;
			if (list == null || gs == null) return 0;
			bool teams = gs.LobbySettings.Teams;
			HashSet<int> sides = new HashSet<int>();
			int alive = 0;
			for (int i = 0; i < list.Count; i++)
			{
				Player p = list[i];
				if (p == null || p.IsDefeated) continue;
				alive++;
				sides.Add(p.Team != null ? p.Team.Index : -1);
			}
			return teams ? sides.Count : alive;
		}

		private static void Begin(Player p, List<ulong> voters)
		{
			busy = true;
			vote = new Vote { Seq = ++seq, Dead = p.InitialOwnerId, Voters = voters };
			int seconds = Seconds;
			int n = vote.Seq;
			ModClock.At(seconds + 1f, () => Timeout(n));
			Publish(new ReviveVoteState { Seq = vote.Seq, Stage = ReviveStage.Vote, Dead = p.InitialOwnerId, Seconds = seconds, Voters = voters });
			Post("log.vote", p);
			DevLog.Info($"[Mods] revive: vote {vote.Seq} about {p.UserName}, {voters.Count} voter(s), {seconds} s");
			foreach (ulong id in voters.ToArray())
			{
				bool? b = BallotOf(id);
				if (b.HasValue) Receive(id, n, b.Value);
			}
		}

		private static void OnValuesHost(ulong steamId)
		{
			if (!On || !IsHost || vote == null || !vote.Open || !vote.Voters.Contains(steamId)) return;
			bool? b = BallotOf(steamId);
			if (b.HasValue) Receive(steamId, vote.Seq, b.Value);
		}

		public static void Receive(ulong voter, int n, bool yes)
		{
			Vote v = vote;
			if (v == null || !v.Open || v.Seq != n || !v.Voters.Contains(voter) || v.Ballots.ContainsKey(voter)) return;
			v.Ballots[voter] = yes;
			Decide(v);
		}

		private static void Decide(Vote v)
		{
			if (v == null || !v.Open) return;
			int n = 0;
			for (int i = 0; i < v.Voters.Count; i++)
			{
				ulong id = v.Voters[i];
				Player p;
				if (v.Ballots.ContainsKey(id) || ((p = Find(id)) != null && p.IsConnected)) n++;
			}
			int y = 0;
			foreach (bool b in v.Ballots.Values)
				if (b) y++;
			int no = v.Ballots.Count - y;
			if (n == 0) Fail(y, no);
			else if (y * 2 > n) Pass(y, no);
			else if (no * 2 >= n) Fail(y, no);
		}

		private static void Recheck()
		{
			if (!On || !IsHost || vote == null || !vote.Open) return;
			try { Decide(vote); }
			catch (Exception e) { Debug.LogError("[Mods] revive (vote after a player left): " + e); }
		}

		private static void Timeout(int n)
		{
			Vote v = vote;
			if (v == null || !v.Open || v.Seq != n) return;
			int y = 0;
			foreach (bool b in v.Ballots.Values)
				if (b) y++;
			Fail(y, v.Ballots.Count - y);
		}

		private static void Pass(int yes, int no)
		{
			Vote v = vote;
			v.Open = false;
			int face = rng.Next(FaceCount);
			ReviveOutcome outcome = Faces[face];
			Publish(new ReviveVoteState { Seq = v.Seq, Stage = ReviveStage.Spin, Dead = v.Dead, Face = face, Voters = v.Voters, Yes = yes, No = no });
			Post("log.passed", Find(v.Dead), yes, v.Voters.Count);
			DevLog.Info($"[Mods] revive: vote {v.Seq} passed ({yes} yes, {no} no); face {face}: {outcome}");
			if (outcome != ReviveOutcome.Out) comeback[v.Dead] = outcome;
			ulong dead = v.Dead;
			ModClock.At(SpinSeconds, () =>
			{
				Post("log.result." + outcome.ToString().ToLowerInvariant(), Find(dead));
				Done();
			});
		}

		private static void Fail(int yes, int no)
		{
			Vote v = vote;
			v.Open = false;
			Publish(new ReviveVoteState { Seq = v.Seq, Stage = ReviveStage.Fail, Dead = v.Dead, Voters = v.Voters, Yes = yes, No = no });
			Post("log.failed", Find(v.Dead), yes, no);
			DevLog.Info($"[Mods] revive: vote {v.Seq} failed ({yes} yes, {no} no)");
			ModClock.At(3f, Done);
		}

		private static void Done()
		{
			busy = false;
			vote = null;
			if (ModLobby.MatchRunning && On) Next();
		}

		private static void Publish(ReviveVoteState s)
		{
			if (ModLobby.InLobby) PlayerValues.Set(StateKey, s.Write());
			Apply(s);
		}

		/// <summary>A line in the game's log (host language; the game sends it to everybody); {0} is the player's name.</summary>
		private static void Post(string key, Player p, params object[] numbers)
		{
			try
			{
				GameState gs = Game;
				if (gs == null || gs.log == null) return;
				const string mark = "\u0001";
				object[] args = new object[numbers.Length + 1];
				args[0] = mark;
				Array.Copy(numbers, 0, args, 1, numbers.Length);
				string[] parts = T(key, args).Split(new[] { mark }, StringSplitOptions.None);
				List<ITextElement> elements = new List<ITextElement>(parts.Length * 2);
				for (int i = 0; i < parts.Length; i++)
				{
					if (i > 0)
					{
						if (p != null) elements.Add(new ITextElement.Player { value = p });
						else elements.Add(new ITextElement.Raw { value = "?" });
					}
					if (parts[i].Length > 0) elements.Add(new ITextElement.Raw { value = parts[i] });
				}
				gs.log.AddMessage(new StructuredText(elements.ToArray()));
			}
			catch (Exception e) { Debug.LogError("[Mods] revive (log line): " + e.Message); }
		}

		// ------------------------------------------------------------------ host: terrain copies and putting an island back (Snapshots.cs)

		private static void Take(Player p, bool alsoStart)
		{
			IslandGrid grid = p.Island != null ? p.Island.grid : null;
			if (grid == null) return;
			ulong id = p.InitialOwnerId;
			if (!latest.TryGetValue(id, out Terrain t)) latest[id] = t = new Terrain();
			t.Ground = grid.CopyGround(t.Ground);
			t.Nature = grid.CopyNature(t.Nature);
			if (alsoStart && !start.ContainsKey(id))
				start[id] = new Terrain { Ground = grid.CopyGround(null), Nature = grid.CopyNature(null) };
		}

		public static bool HasCastle(IslandGrid grid)
		{
			if (grid == null) return false;
			foreach (Building b in grid.Buildings)
				if (b.type != null && b.type.name == BuildingTypeName.CASTLE) return true;
			return false;
		}

		private static bool HasCapacity(Statistics.SyncData s)
		{
			ResourceAmount c = s.storage.capacity;
			return c.food + c.wood + c.stone + c.gold + c.hammer + c.culture + c.military > 0;
		}

		private static bool FindKey(SnapshotStore store, int player, bool last, out SnapshotStore.Key key)
		{
			key = default;
			int maxTurn = store.MaxTurn, maxPhase = store.MaxPhase;
			for (int i = 0; i <= maxTurn; i++)
			{
				int turn = last ? maxTurn - i : i;
				for (int j = 0; j <= maxPhase; j++)
				{
					int phase = last ? maxPhase - j : j;
					SnapshotStore.Key k = new SnapshotStore.Key(player, turn, phase);
					if (!store.TryGetStatistics(k, out Statistics.SyncData stats) || !store.TryGetGrid(k, out _)) continue;
					if (!HasCapacity(stats)) continue;
					key = k;
					return true;
				}
			}
			return false;
		}

		private static bool Restore(Player p, ReviveOutcome outcome, out string why)
		{
			why = string.Empty;
			Island island = p.Island;
			IslandGrid grid = island != null ? island.grid : null;
			Statistics stats = island != null ? island.statistics : null;
			GameState gs = island != null ? island.GameState : null;
			SnapshotStore store = gs != null ? gs.snapshotStore : null;
			if (grid == null || stats == null || store == null)
			{
				why = "no island";
				return false;
			}
			bool fresh = outcome == ReviveOutcome.Fresh;
			int index = gs.Players.IndexOf(p);
			if (index < 0 || !FindKey(store, index, !fresh, out SnapshotStore.Key key))
			{
				why = "the game kept no state of this island with a castle";
				return false;
			}
			store.TryGetGrid(key, out IslandGrid.SyncData stored);
			IslandGrid.SyncData data = new IslandGrid.SyncData
			{
				buildings = stored.buildings,
				remains = stored.remains,
				innerCliffs = stored.innerCliffs,
				groundTiles = stored.groundTiles,
				natureTiles = stored.natureTiles,
			};
			Terrain terrain = (fresh ? start : latest).TryGetValue(p.InitialOwnerId, out Terrain t) ? t : null;
			if (terrain != null && terrain.Ground != null && terrain.Nature != null && stored.groundTiles != null && terrain.Ground.Length == stored.groundTiles.Length)
			{
				data.groundTiles = (GroundTile[])terrain.Ground.Clone();
				data.natureTiles = (NatureTile?[])terrain.Nature.Clone();
			}
			else if (terrain != null) Debug.LogWarning("[Mods] revive: the terrain copy does not fit the island; the terrain stays as it is now");
			else Debug.LogWarning("[Mods] revive: no terrain copy of " + p.UserName + "; the terrain stays as it is now");

			store.TryGetStatistics(key, out Statistics.SyncData s);
			ResourceAmount amount = s.storage.stored;
			ResourceAmount capacity = s.storage.capacity;
			if (outcome == ReviveOutcome.NoCulture) amount.culture = 0;
			else if (fresh)
				amount = new ResourceAmount { food = capacity.food, wood = capacity.wood, stone = capacity.stone, military = capacity.military, gold = 0, hammer = 10, culture = 15, disaster = 0 };
			s.storage = new ResourceStorage(amount, capacity);

			IslandGrid.SyncData backup = default;
			bool haveBackup = false;
			try
			{
				backup = grid.CopyOfData();
				haveBackup = true;
			}
			catch (Exception e) { Debug.LogWarning("[Mods] revive: could not copy the island before putting it back: " + e.Message); }
			try
			{
				grid.ApplySync(data);
			}
			catch (Exception e)
			{
				why = "the game refused the island: " + (e.Message ?? string.Empty).Split('\n')[0].Trim();
				if (haveBackup)
				{
					try { grid.ApplySync(backup); }
					catch (Exception e2) { Debug.LogError("[Mods] revive: putting the island back as it was failed too: " + e2.Message); }
				}
				try { island.Sync(); }
				catch (Exception e3) { Debug.LogWarning("[Mods] revive: sync after the failure: " + e3.Message); }
				return false;
			}
			stats.ApplySync(s);
			island.Recompute();
			p.IsDefeated = false;
			island.Sync();
			DevLog.Info($"[Mods] revive: {p.UserName} is back ({outcome}) from the game's state of turn {key.Turn}, phase {key.Phase}" + (terrain == null ? " (current terrain)" : string.Empty));
			return true;
		}
	}
}
