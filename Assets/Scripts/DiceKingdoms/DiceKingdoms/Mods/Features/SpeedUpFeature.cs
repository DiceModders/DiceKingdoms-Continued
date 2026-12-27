using System;
using System.Collections.Generic;
using System.Globalization;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	public enum SpeedStage
	{
		None = 0,
		Vote = 1,
		Passed = 2,
		Failed = 3,
		/// <summary>The host set the speed with the console command <c>speed</c> (no vote).</summary>
		Set = 4
	}

	/// <summary>One piece of the speed-up clock: phase time = (network time - <see cref="RawAt"/>) * <see cref="Factor"/> + <see cref="ScaledAt"/>.</summary>
	public struct SpeedSegment
	{
		public float Factor;
		public float RawAt;
		public float ScaledAt;

		public static readonly SpeedSegment Identity = new SpeedSegment { Factor = 1f, RawAt = 0f, ScaledAt = 0f };

		public bool IsIdentity => Factor == 1f && RawAt == 0f && ScaledAt == 0f;

		public float Map(float raw) => (raw - RawAt) * Factor + ScaledAt;

		public bool SameAs(SpeedSegment o) => Bits(Factor) == Bits(o.Factor) && Bits(RawAt) == Bits(o.RawAt) && Bits(ScaledAt) == Bits(o.ScaledAt);

		internal static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
	}

	/// <summary>
	/// The game host's published speed-up state (member data <c>v.speedup.state</c>):
	/// <c>s1|match|seq|stage|target|seconds|voters|yes|no|starter|current|pending</c>; a segment is <c>factor,rawAt,scaledAt</c> as the floats' bits in hex
	/// (every computer uses exactly the same numbers), the pending segment is empty when there is none. <c>match</c> ties the state to this match
	/// (Steam keeps member data between matches).
	/// </summary>
	public sealed class SpeedUpState
	{
		public string Match = string.Empty;
		public int Seq;
		public SpeedStage Stage;
		public int Target = 1;
		public int Seconds;
		public List<ulong> Voters = new List<ulong>();
		public int Yes, No;
		/// <summary>Who started the vote: the host's Steam id, 0 = the vote of turn 20.</summary>
		public ulong Starter;
		public SpeedSegment Current = SpeedSegment.Identity;
		public bool HasPending;
		public SpeedSegment Pending;

		private static string Hex(float f) => SpeedSegment.Bits(f).ToString("x8", CultureInfo.InvariantCulture);

		private static string Write(SpeedSegment s) => Hex(s.Factor) + "," + Hex(s.RawAt) + "," + Hex(s.ScaledAt);

		private static bool TryRead(string raw, out SpeedSegment s)
		{
			s = SpeedSegment.Identity;
			string[] p = raw.Split(',');
			if (p.Length != 3) return false;
			if (!int.TryParse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int f)
				|| !int.TryParse(p[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int r)
				|| !int.TryParse(p[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int c)) return false;
			s = new SpeedSegment { Factor = BitConverter.Int32BitsToSingle(f), RawAt = BitConverter.Int32BitsToSingle(r), ScaledAt = BitConverter.Int32BitsToSingle(c) };
			return IsSane(s.Factor) && !float.IsNaN(s.RawAt) && !float.IsInfinity(s.RawAt) && !float.IsNaN(s.ScaledAt) && !float.IsInfinity(s.ScaledAt);
		}

		private static bool IsSane(float factor) => !float.IsNaN(factor) && factor >= 0.25f && factor <= 4f;

		public string Write()
		{
			CultureInfo inv = CultureInfo.InvariantCulture;
			return string.Join("|", "s1", Match ?? string.Empty, Seq.ToString(inv), ((int)Stage).ToString(inv), Target.ToString(inv), Seconds.ToString(inv),
				string.Join(",", Voters), Yes.ToString(inv), No.ToString(inv), Starter.ToString(inv), Write(Current), HasPending ? Write(Pending) : string.Empty);
		}

		public static SpeedUpState Read(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return null;
			string[] p = raw.Split('|');
			if (p.Length < 12 || p[0] != "s1") return null;
			CultureInfo inv = CultureInfo.InvariantCulture;
			SpeedUpState s = new SpeedUpState { Match = p[1] };
			if (!int.TryParse(p[2], NumberStyles.Integer, inv, out s.Seq)) return null;
			if (!int.TryParse(p[3], NumberStyles.Integer, inv, out int stage) || stage < 0 || stage > 4) return null;
			s.Stage = (SpeedStage)stage;
			int.TryParse(p[4], NumberStyles.Integer, inv, out s.Target);
			int.TryParse(p[5], NumberStyles.Integer, inv, out s.Seconds);
			foreach (string v in p[6].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
				if (ulong.TryParse(v, NumberStyles.Integer, inv, out ulong id)) s.Voters.Add(id);
			int.TryParse(p[7], NumberStyles.Integer, inv, out s.Yes);
			int.TryParse(p[8], NumberStyles.Integer, inv, out s.No);
			ulong.TryParse(p[9], NumberStyles.Integer, inv, out s.Starter);
			if (!TryRead(p[10], out s.Current)) return null;
			if (p[11].Length > 0)
			{
				if (!TryRead(p[11], out s.Pending)) return null;
				s.HasPending = true;
			}
			return s;
		}
	}

	/// <summary>
	/// Built-in Speed-up. The players vote to run the match faster: one automatic vote
	/// when turn 20 starts, and the CURRENT game host (GameState.OwnerClientId; after a host change the new host) can start a vote at any time,
	/// once every 2 turns (from the last vote). Voters = the connected human players; more than half yes passes, half or more no fails, no answer
	/// in time fails (Revive's rule). A passed vote switches the phase clock (<see cref="Map"/>, used by Cheats.NetworkTime = ITurnPhase.Time:
	/// timers, banners, combat ticks) and Time.timeScale (animations, playback) to the lobby rule's factor (x2 by default) at a network time the host
	/// picks 2 s ahead, the same on every computer: the host publishes the clock's pieces with their exact float bits. Combat stays fixed-step
	/// (one tick per 0.1 s of phase time), so results do not change - only how fast they play. When already faster the vote is about going back
	/// to normal speed.
	/// <para>Compatibility: its two lobby rules publish <c>speedup.on@1.0.0</c> / <c>speedup.factor@1.0.0</c>; one lobby member without them (any
	/// original-game player without the Speed-up mod) makes the rule fall back to off at the freeze, and the match guard refuses a rejoin of
	/// someone without it while it is in use. With the rule off (or the feature switched off) <see cref="Map"/> returns its input unchanged.</para>
	/// </summary>
	public static class SpeedUpFeature
	{
		public const string StateKey = "speedup.state";
		public const string BallotKey = "speedup.ballot";
		/// <summary>The turn of the automatic vote: the lobby rule <c>speedup.autoTurn</c> (1..100, 20 by default; fixed for the match).</summary>
		public static int AutoVoteTurn => rules?.AutoTurn != null ? Math.Clamp(rules.AutoTurn.Value, 1, 100) : KnownRules.SpeedUpAutoTurnDefault;
		public const int CooldownTurns = 2;
		public const int VoteSeconds = 30;
		/// <summary>How far ahead (network seconds) the host puts the switch, so the state reaches every computer first.</summary>
		public const float SwitchLead = 2f;

		private sealed class Vote
		{
			public int Seq;
			public int Target;
			public ulong Starter;
			public List<ulong> Voters = new List<ulong>();
			public readonly Dictionary<ulong, bool> Ballots = new Dictionary<ulong, bool>();
			public bool Open = true;
		}

		private static KnownRules.SpeedUpSet rules;
		private static bool installed;

		// the clock (every computer)
		private static bool active;
		private static SpeedSegment current = SpeedSegment.Identity;
		private static bool hasPending;
		private static SpeedSegment pending;
		private static bool timeScaleSet;

		// host
		private static readonly System.Random rng = new System.Random();
		private static Vote vote;
		private static int seq;
		private static int lastVoteTurn = int.MinValue / 2;
		private static bool autoDone;
		private static float voteEndsAt = -1f;
		private static string matchKey = string.Empty;
		private static string lastForeign;
		private static ulong readFrom;

		// every computer
		private static readonly Dictionary<int, bool> mine = new Dictionary<int, bool>();
		private static float receivedAt;

		public static KnownRules.SpeedUpSet Rules => rules;

		/// <summary>The feature's switch and the (frozen) rule: votes (turn 20, the host's button).</summary>
		public static bool On => rules != null && ModFeatures.SpeedUp.IsOn && rules.On.Value;

		/// <summary>The feature is on here and a match runs: this computer follows the game host's speed state (vote or the host's console command).</summary>
		public static bool Synced => rules != null && ModFeatures.SpeedUp.IsOn && ModLobby.MatchRunning;

		/// <summary>The phase clock is not the game's own (a switch happened or waits): the match guard asks joiners for the tag.</summary>
		public static bool InUse => active;

		/// <summary>The rule's factor (1..3).</summary>
		public static int Factor => rules != null ? Math.Clamp(rules.Factor.Value, 1, 3) : 2;

		/// <summary>The factor the phase clock runs with now (1 = normal).</summary>
		public static float CurrentFactor => active ? current.Factor : 1f;

		/// <summary>The last state the host published in this match (or this host's own), or null.</summary>
		public static SpeedUpState Current { get; private set; }

		/// <summary>A new vote, a stage change or a speed change.</summary>
		public static event Action Changed;

		/// <summary>Somebody's ballot changed while a vote is open.</summary>
		public static event Action BallotsChanged;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.SpeedUp, "speedup");
			rules = KnownRules.RegisterSpeedUp();
			ModMatch.Started += OnStarted;
			ModMatch.Rejoined += OnRejoined;
			ModMatch.Ended += OnEnded;
			ModMatch.GameOver += OnGameOver;
			ModMatch.PhaseEntered += OnPhase;
			PlayerValues.Changed += OnValues;
			ModLobby.Changed += Recheck;
			SpeedUpUi.Install();
			ModFeatures.SpeedUp.MarkAvailable();
		}

		internal static string T(string key, params object[] values) => BuiltInTexts.T(BuiltInMods.SpeedUp, key, values);

		private static void Raise(Action handler, string what) => ModEvents.Raise(handler, what);

		// ------------------------------------------------------------------ the clock

		/// <summary>
		/// The phase clock's network time (Cheats.NetworkTime): <paramref name="raw"/> itself while the speed-up is not in use, else the clock's
		/// current piece (a pending switch whose network time has come becomes the current piece first).
		/// </summary>
		public static float Map(float raw)
		{
			if (!active) return raw;
			if (hasPending && raw >= pending.RawAt) Commit();
			return current.Map(raw);
		}

		/// <summary>The phase time the clock gives a network time (pending switch included), without changing anything.</summary>
		public static float MapAt(float raw)
		{
			if (!active) return raw;
			return hasPending && raw >= pending.RawAt ? pending.Map(raw) : current.Map(raw);
		}

		private static void Commit()
		{
			current = pending;
			hasPending = false;
			ApplyTimeScale();
			DevLog.Info($"[Mods] speed-up: the game runs at x{current.Factor.ToString(CultureInfo.InvariantCulture)} now.");
			Raise(Changed, "speed-up changed");
		}

		private static void ApplyTimeScale()
		{
			float f = current.Factor;
			if (f == 1f && !timeScaleSet) return;
			Time.timeScale = f;
			timeScaleSet = f != 1f;
		}

		/// <summary>Takes the host's clock (exact floats); a switch whose time has passed is applied at once (the clock jumps to it).</summary>
		private static void SetClock(SpeedSegment now, bool withPending, SpeedSegment next)
		{
			bool same = current.SameAs(now) && hasPending == withPending && (!withPending || pending.SameAs(next));
			if (same) return;
			current = now;
			hasPending = withPending;
			pending = next;
			active = !now.IsIdentity || withPending;
			ApplyTimeScale();
			if (hasPending) SpeedUpClock.Watch();
			else Raise(Changed, "speed-up changed");
		}

		/// <summary>Back to the game's own clock (match start / end); the time scale only if this feature changed it.</summary>
		private static void ResetClock()
		{
			active = false;
			current = SpeedSegment.Identity;
			hasPending = false;
			pending = default;
			if (timeScaleSet)
			{
				Time.timeScale = 1f;
				timeScaleSet = false;
			}
		}

		/// <summary>Every frame while a switch waits for its network time (<see cref="SpeedUpClock"/>).</summary>
		internal static bool CheckPending()
		{
			if (!hasPending) return false;
			MLAPI.NetworkingManager net = MLAPI.NetworkingManager.Singleton;
			if (net != null) Map(net.NetworkTime);
			return hasPending;
		}

		// ------------------------------------------------------------------ players

		private static GameState Game => ModMatch.Game;

		private static bool IsGameHost(Player p)
		{
			GameState gs = Game;
			return p != null && gs != null && !p.IsAI && p.InitialOwnerId == gs.OwnerClientId;
		}

		/// <summary>The local player hosts the match now (the game host, which follows a host change).</summary>
		public static bool IsHost => IsGameHost(Player.LocalPlayer);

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

		/// <summary>
		/// This match's key: the islands' places (the host lays them out at random every match; a restored match keeps them), so a state left in
		/// Steam from an earlier match is never taken for this one.
		/// </summary>
		private static string MatchKey()
		{
			GameState gs = Game;
			if (gs == null || gs.islands.Count == 0) return "0";
			List<long> places = new List<long>(gs.islands.Count);
			for (int i = 0; i < gs.islands.Count; i++)
			{
				Island island = gs.islands[i];
				if (island == null) continue;
				Vector3 p = island.transform.position;
				places.Add(((long)Mathf.RoundToInt(p.x) << 32) ^ (uint)Mathf.RoundToInt(p.z));
			}
			places.Sort();
			ulong h = 1469598103934665603UL;
			for (int i = 0; i < places.Count; i++)
			{
				h ^= (ulong)places[i];
				h *= 1099511628211UL;
			}
			return h.ToString("x16", CultureInfo.InvariantCulture);
		}

		// ------------------------------------------------------------------ match events

		private static void OnStarted()
		{
			ResetClock();
			Current = null;
			mine.Clear();
			vote = null;
			voteEndsAt = -1f;
			SpeedUpClock.StopVote();
			matchKey = MatchKey();
			GameState gs = Game;
			int turn = gs != null ? gs.TurnCounter : 0;
			autoDone = turn > AutoVoteTurn;
			lastVoteTurn = int.MinValue / 2;
			if (ModLobby.InLobby) PlayerValues.Set(BallotKey, string.Empty);
			// every computer with the feature follows the host's clock (votes need the lobby rule; the host's console `speed` does not)
			if (!ModFeatures.SpeedUp.IsOn) return;
			if (IsHost)
			{
				seq = rng.Next(1, 1_000_000) * 100;
				Publish(new SpeedUpState { Match = matchKey, Seq = seq });
			}
			else ReadHost();
			Raise(Changed, "speed-up changed");
		}

		private static void OnRejoined()
		{
			if (!ModFeatures.SpeedUp.IsOn) return;
			matchKey = MatchKey();
			if (!IsHost) ReadHost();
			Raise(Changed, "speed-up changed");
		}

		private static void OnEnded()
		{
			ResetClock();
			Current = null;
			mine.Clear();
			vote = null;
			voteEndsAt = -1f;
			SpeedUpClock.StopVote();
			if (ModLobby.InLobby)
			{
				PlayerValues.Set(BallotKey, string.Empty);
				if (IsHostOfLobbyValues) PlayerValues.Set(StateKey, string.Empty);
			}
			Raise(Changed, "speed-up changed");
		}

		// the last computer that published a state clears it (the game host may be gone already at the match end)
		private static bool IsHostOfLobbyValues => !string.IsNullOrEmpty(PlayerValues.Get(ModLobby.LocalSteamId, StateKey));

		private static void OnGameOver()
		{
			if (vote != null) vote.Open = false;
			voteEndsAt = -1f;
			SpeedUpClock.StopVote();
		}

		private static void OnPhase(MatchPhase phase)
		{
			if (!Synced) return;
			if (!IsHost)
			{
				// a new game host (migration) restarts the match on the game's own clock until it publishes its state: follow it at once
				ulong host = HostId;
				if (host != readFrom) ReadHost();
				return;
			}
			if (!On) return; // the vote of turn 20 needs the lobby rule
			try
			{
				if (!autoDone && ModMatch.Turn >= AutoVoteTurn)
				{
					autoDone = true;
					// already faster (the host's console `speed`): the vote is about going back to normal, like the host's button
					int target = NextTarget;
					if ((vote == null || !vote.Open) && (target != 1 || CurrentFactor != 1f)) Begin(target, 0UL);
				}
			}
			catch (Exception e) { Debug.LogError("[Mods] speed-up (phase): " + e); }
		}

		// ------------------------------------------------------------------ votes (every computer)

		private static void OnValues(ulong steamId)
		{
			if (!Synced) return;
			if (!IsHost && steamId == HostId) ReadHost();
			if (Current != null && Current.Stage == SpeedStage.Vote)
			{
				if (IsHost && vote != null && vote.Open && vote.Voters.Contains(steamId))
				{
					bool? b = BallotOf(steamId);
					if (b.HasValue) Receive(steamId, vote.Seq, b.Value);
				}
				Raise(BallotsChanged, "speed-up ballots");
			}
		}

		/// <summary>The current game host's state for this match: its clock and vote (another match's or none: the game's own clock).</summary>
		private static void ReadHost()
		{
			if (IsHost) return;
			matchKey = MatchKey(); // islands that arrived late count too
			readFrom = HostId;
			SpeedUpState s = SpeedUpState.Read(PlayerValues.Get(readFrom, StateKey));
			if (s != null && s.Match != matchKey && s.Match != lastForeign)
			{
				lastForeign = s.Match;
				DevLog.Info($"[Mods] speed-up: the host's state belongs to another match ({s.Match}, this one {matchKey}); the game's own clock is used.");
			}
			if (s == null || s.Match != matchKey)
			{
				if (active) ResetClock();
				if (Current != null)
				{
					Current = null;
					Raise(Changed, "speed-up changed");
				}
				return;
			}
			Apply(s);
		}

		private static void Apply(SpeedUpState s)
		{
			SetClock(s.Current, s.HasPending, s.Pending);
			bool news = Current == null || Current.Seq != s.Seq || Current.Stage != s.Stage;
			Current = s;
			if (!news) return;
			receivedAt = Time.unscaledTime;
			if (s.Stage == SpeedStage.Vote) SpeedUpClock.StartVote();
			else SpeedUpClock.StopVote();
			Raise(Changed, "speed-up changed");
		}

		public static int SecondsLeft => Current == null || Current.Stage != SpeedStage.Vote ? 0
			: Math.Max(0, (int)Math.Ceiling(Current.Seconds - (Time.unscaledTime - receivedAt)));

		public static bool CanVote
		{
			get
			{
				SpeedUpState s = Current;
				return s != null && s.Stage == SpeedStage.Vote && s.Voters.Contains(LocalId) && !mine.ContainsKey(s.Seq) && SecondsLeft > 0;
			}
		}

		public static bool? MyBallot => Current != null && mine.TryGetValue(Current.Seq, out bool yes) ? yes : (bool?)null;

		public static bool? BallotOf(ulong id)
		{
			SpeedUpState s = Current;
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
			Raise(BallotsChanged, "speed-up ballots");
		}

		// ------------------------------------------------------------------ the host's button

		/// <summary>Why the host cannot start a vote now (null: it can). Text in the current language.</summary>
		public static string WhyNot()
		{
			if (!On || !ModLobby.MatchRunning) return T("window.off");
			if (!IsHost) return T("window.hostOnly");
			if (vote != null && vote.Open) return T("window.busy");
			if (Factor <= 1 && CurrentFactor == 1f) return T("window.factorOne");
			int turn = ModMatch.Turn;
			if (turn - lastVoteTurn < CooldownTurns) return T("window.cooldown", lastVoteTurn + CooldownTurns);
			return null;
		}

		/// <summary>What the next vote would be about: the rule's factor, or 1 (back to normal) while faster.</summary>
		public static int NextTarget => CurrentFactor == 1f ? Factor : 1;

		/// <summary>The host starts a vote; it votes Yes / No in the window like everybody else (no automatic yes).</summary>
		public static bool StartVote()
		{
			if (WhyNot() != null) return false;
			Begin(NextTarget, LocalId);
			return true;
		}

		// ------------------------------------------------------------------ host: votes

		private static void Begin(int target, ulong starter)
		{
			List<ulong> voters = new List<ulong>();
			List<Player> list = Players;
			for (int i = 0; list != null && i < list.Count; i++)
			{
				Player v = list[i];
				if (v != null && !v.IsAI && v.IsConnected) voters.Add(v.InitialOwnerId);
			}
			if (voters.Count == 0) return;
			lastVoteTurn = ModMatch.Turn;
			vote = new Vote { Seq = ++seq, Target = target, Starter = starter, Voters = voters };
			voteEndsAt = Time.unscaledTime + VoteSeconds + 1f;
			SpeedUpState s = State(SpeedStage.Vote, vote);
			s.Seconds = VoteSeconds;
			Publish(s);
			Post(target == 1 ? "log.voteNormal" : "log.vote", target);
			DevLog.Info($"[Mods] speed-up: vote {vote.Seq} for x{target} ({(starter == 0 ? "turn " + AutoVoteTurn : "the host")}), {voters.Count} voter(s)");
			foreach (ulong id in voters.ToArray())
			{
				bool? b = BallotOf(id);
				if (b.HasValue) Receive(id, vote.Seq, b.Value);
			}
		}

		private static SpeedUpState State(SpeedStage stage, Vote v)
		{
			return new SpeedUpState
			{
				Match = matchKey,
				Seq = v != null ? v.Seq : seq,
				Stage = stage,
				Target = v != null ? v.Target : 1,
				Voters = v != null ? v.Voters : new List<ulong>(),
				Starter = v != null ? v.Starter : 0UL,
				Current = current,
				HasPending = hasPending,
				Pending = pending
			};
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
			catch (Exception e) { Debug.LogError("[Mods] speed-up (vote after a player left): " + e); }
		}

		/// <summary>Host, every frame while its vote is open (<see cref="SpeedUpClock"/>): no answer in time fails.</summary>
		internal static void CheckTimeout()
		{
			Vote v = vote;
			if (v == null || !v.Open || voteEndsAt < 0f || Time.unscaledTime < voteEndsAt) return;
			int y = 0;
			foreach (bool b in v.Ballots.Values)
				if (b) y++;
			Fail(y, v.Ballots.Count - y);
		}

		internal static bool HostVoteOpen => vote != null && vote.Open && IsHost;

		private static void Pass(int yes, int no)
		{
			Vote v = vote;
			v.Open = false;
			voteEndsAt = -1f;
			float at = PlanSwitch(v.Target);
			SpeedUpState s = State(SpeedStage.Passed, v);
			s.Yes = yes;
			s.No = no;
			Publish(s);
			Post(v.Target == 1 ? "log.passedNormal" : "log.passed", v.Target);
			DevLog.Info($"[Mods] speed-up: vote {v.Seq} passed ({yes} yes, {no} no); x{v.Target} at network time {at.ToString("0.000", CultureInfo.InvariantCulture)}");
		}

		/// <summary>
		/// Host: plans the switch to <paramref name="factor"/> on its clock: a network time 2 s ahead (after a still waiting switch), the phase time
		/// the clock gives it now (continuous), the new factor. Returns the switch's network time.
		/// </summary>
		private static float PlanSwitch(float factor)
		{
			MLAPI.NetworkingManager net = MLAPI.NetworkingManager.Singleton;
			float now = net != null ? net.NetworkTime : 0f;
			float at = now + SwitchLead;
			if (hasPending && at <= pending.RawAt) at = pending.RawAt + 0.1f;
			SpeedSegment from = hasPending && at >= pending.RawAt ? pending : current;
			SpeedSegment next = new SpeedSegment { Factor = factor, RawAt = at, ScaledAt = from.Map(at) };
			SetClock(from, true, next);
			return at;
		}

		// ------------------------------------------------------------------ the console command `speed` (Cheats.FrontCommandSpeed)

		public const float MinConsoleFactor = 0.25f, MaxConsoleFactor = 4f;

		/// <summary>
		/// True when `speed` must go through the synced clock instead of the original local cheat: a match with two or more human players
		/// (the original refuses the cheat there: Cheats.get_Available = fewer than 2 humans), or any match with the Speed-up rule on (so the
		/// window shows it). A solo match without the rule keeps the original command exactly.
		/// </summary>
		public static bool HandlesConsole()
		{
			if (rules == null || !ModLobby.MatchRunning || Game == null) return false;
			return Humans() >= 2 || On;
		}

		private static int Humans()
		{
			int n = 0;
			List<Player> list = Players;
			for (int i = 0; list != null && i < list.Count; i++)
				if (list[i] != null && !list[i].IsAI) n++;
			return n;
		}

		/// <summary>
		/// The host's `speed N` for everybody: the same synced switch as a passed vote (same state, the window shows it, later votes / commands
		/// continue from it). Refused (with the reason) for a non-host, when this computer has the feature off, when a lobby member lacks
		/// DiceKingdoms Speed-up (an original-game player could not follow), during a vote, or for a factor outside 0.25 .. 4.
		/// </summary>
		public static bool ConsoleSpeed(float factor, out string message)
		{
			if (!ModFeatures.SpeedUp.IsOn) { message = "Speed-up is switched off on this computer (Settings > Game), so the speed cannot change for everyone."; return false; }
			if (!IsHost) { message = "Only the host can change the game speed."; return false; }
			if (float.IsNaN(factor) || factor < MinConsoleFactor || factor > MaxConsoleFactor)
			{
				message = $"The speed must be between {MinConsoleFactor.ToString(CultureInfo.InvariantCulture)} and {MaxConsoleFactor.ToString(CultureInfo.InvariantCulture)}.";
				return false;
			}
			string missing = rules != null ? LobbyRules.FirstMissing(rules.On) : null;
			if (missing != null) { message = $"{missing} does not have {BuiltInMods.SpeedUp.Name} {BuiltInMods.SpeedUp.Version}, so the speed cannot change for everyone."; return false; }
			if (vote != null && vote.Open) { message = "A speed vote is running; try again when it has ended."; return false; }
			float at = PlanSwitch(factor);
			SpeedUpState s = State(SpeedStage.Set, null);
			s.Seq = ++seq; // a new state number: every computer sees a new event, also for a second command in a row
			s.Starter = LocalId;
			s.Target = Mathf.Max(1, Mathf.RoundToInt(factor));
			Publish(s);
			string shown = factor.ToString("0.##", CultureInfo.InvariantCulture);
			Post("log.set", shown);
			DevLog.Info($"[Mods] speed-up: the host set x{shown} at network time {at.ToString("0.000", CultureInfo.InvariantCulture)} (console)");
			message = $"Game speed x{shown} for everyone in {SwitchLead.ToString(CultureInfo.InvariantCulture)} s.";
			return true;
		}

		private static void Fail(int yes, int no)
		{
			Vote v = vote;
			v.Open = false;
			voteEndsAt = -1f;
			SpeedUpState s = State(SpeedStage.Failed, v);
			s.Yes = yes;
			s.No = no;
			Publish(s);
			Post("log.failed", yes, no);
			DevLog.Info($"[Mods] speed-up: vote {v.Seq} failed ({yes} yes, {no} no)");
		}

		private static void Publish(SpeedUpState s)
		{
			if (ModLobby.InLobby) PlayerValues.Set(StateKey, s.Write());
			Apply(s);
		}

		/// <summary>A line in the game's log (host language; the game sends it to everybody).</summary>
		private static void Post(string key, params object[] values)
		{
			try
			{
				GameState gs = Game;
				if (gs == null || gs.log == null) return;
				gs.log.AddMessage(new StructuredText(new ITextElement[] { new ITextElement.Raw { value = T(key, values) } }));
			}
			catch (Exception e) { Debug.LogError("[Mods] speed-up (log line): " + e.Message); }
		}
	}

	/// <summary>
	/// A hidden object that runs only while a switch waits for its network time (it applies it on time on every computer, also when nothing asks
	/// the phase clock) or while a vote is open (countdown redraw; on the host: the timeout).
	/// </summary>
	internal sealed class SpeedUpClock : MonoBehaviour
	{
		private static SpeedUpClock instance;
		private static bool watching, voting;
		private static float nextTick;

		/// <summary>Called once a second while a vote is open (the window's countdown).</summary>
		public static Action Tick;

		public static void Watch()
		{
			watching = true;
			Wake();
		}

		public static void StartVote()
		{
			voting = true;
			nextTick = 0f;
			Wake();
		}

		public static void StopVote() => voting = false;

		private static void Wake()
		{
			if (instance == null)
			{
				GameObject go = new GameObject("Built-in speed-up clock") { hideFlags = HideFlags.HideAndDontSave };
				if (Application.isPlaying) DontDestroyOnLoad(go);
				instance = go.AddComponent<SpeedUpClock>();
			}
			instance.gameObject.SetActive(true);
		}

		private void Update()
		{
			if (watching)
			{
				try { watching = SpeedUpFeature.CheckPending(); }
				catch (Exception e)
				{
					watching = false;
					Debug.LogError("[Mods] speed-up clock: " + e);
				}
			}
			if (voting)
			{
				try
				{
					SpeedUpFeature.CheckTimeout();
					float now = Time.unscaledTime;
					if (now >= nextTick)
					{
						nextTick = now + 1f;
						Tick?.Invoke();
					}
				}
				catch (Exception e) { Debug.LogError("[Mods] speed-up vote clock: " + e); }
				if (SpeedUpFeature.Current == null || SpeedUpFeature.Current.Stage != SpeedStage.Vote) voting = false;
			}
			if (!watching && !voting) gameObject.SetActive(false);
		}
	}
}
