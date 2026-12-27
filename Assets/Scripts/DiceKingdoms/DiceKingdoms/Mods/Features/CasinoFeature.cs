using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Built-in Casino 1.0.2 (DiceKingdoms-Casino\src\Casino.cs, CasinoType.cs, Wheel.cs), lock-step identical:
	/// <list type="number">
	/// <item>Build phase of turn T: the spin is mod build action 1 on the island's Casino: stake paid, Pending = LastSpin = T (cooldown in turns).</item>
	/// <item>Host, disasters phase of a later turn (RandomOccurrences): face = FaceOf(the spinner's Starvation seed); the face's disasters are
	/// appended to the sorted list with seeds <c>seed*747796405 + k*2891336453</c> (jackpot: tsunami on every other non-defeated enemy;
	/// robbers from others[(seed&gt;&gt;7) % count]; fire; catastrophe: tsunami + meteorite on self). The list travels in the game's message.</item>
	/// <item>Every computer when the list arrives (ExecuteOccurrences): the same face from the same seed; gold win +winGold gold, each win
	/// +winEach food/wood/stone/gold/hammer/military. The spinner's screen holds the game's disasters until its wheel stops (display only).</item>
	/// </list>
	/// The Casino needs a University, is never for computer players, is limited to 1 per island by default (suggested limit while
	/// <c>casino.on</c> is on for everybody). On = feature switch &amp;&amp; <c>casino.on</c> (frozen). Off: every hook returns at once.
	/// </summary>
	public static class CasinoFeature
	{
		public enum Outcome
		{
			Nothing,
			Gold,
			Each,
			Robbers,
			Fire,
			Jackpot,
			Catastrophe
		}

		private sealed class IslandState
		{
			public int LastSpin = -100;
			public int Pending = -1;
			public int Face = -1;
			public int FaceTurn = -1;
		}

		private static readonly Dictionary<IslandGrid, IslandState> states = new Dictionary<IslandGrid, IslandState>();
		private static KnownRules.CasinoSet rules;
		private static bool installed;
		private static Outcome[] faces;
		private static string facesFor;

		// the game's disaster list held on the spinner's computer until the wheel has stopped
		private static DisastersPhase heldPhase;
		private static DisasterOccurrence[] heldList;
		private static Action heldEnd;

		public static KnownRules.CasinoSet Rules => rules;

		/// <summary>Casino.On: the rule is on for this match (the building type itself always exists).</summary>
		public static bool On => rules != null && ModFeatures.Casino.IsOn && rules.On.Value;

		public static int JackpotPercent => rules != null ? rules.Jackpot.Value : 5;
		public static int WinPercent => rules != null ? rules.Win.Value : 15;
		public static int BadPercent => rules != null ? rules.Bad.Value : 30;
		public static int CatastrophePercent => rules != null ? rules.Catastrophe.Value : 5;
		public static int Stake => rules != null ? rules.Stake.Value : 3;
		public static int Cooldown => rules != null ? rules.Cooldown.Value : 3;
		public static int WinGold => rules != null ? rules.WinGold.Value : 6;
		public static int WinEach => rules != null ? rules.WinEach.Value : 1;

		/// <summary>The four chances of the lobby (Live) added up.</summary>
		public static int ChanceSum => rules == null ? 0 : rules.Jackpot.Live + rules.Win.Live + rules.Bad.Live + rules.Catastrophe.Live;

		public static bool IsChance(LobbyRule<int> rule) => rules != null && (rule == rules.Jackpot || rule == rules.Win || rule == rules.Bad || rule == rules.Catastrophe);

		/// <summary>The local player's face came (face index, outcome): the window shows the wheel; it must call <see cref="Release"/> when it stops.</summary>
		public static event Action<int, Outcome> LocalResult;

		/// <summary>A spin, a result or a match start / end (windows redraw).</summary>
		public static event Action Changed;

		internal static void Install()
		{
			if (installed) return;
			installed = true;
			BuiltInTexts.Load(BuiltInMods.Casino, "casino");
			rules = KnownRules.RegisterCasino();
			ModBuildActions.Register(ModBuildActions.CasinoSpin, "Casino (spin)", Spin);
			// one Casino per island by default where the host can limit buildings, only while the Casino rule is on for everybody
			ModBuildingLimits.SuggestLimit(CasinoType.Name, 1, rules.On);
			ModMatch.Started += Clear;
			ModMatch.Ended += Clear;
			CasinoUi.Install();
			ModFeatures.Casino.MarkAvailable();
		}

		private static void Clear()
		{
			states.Clear();
			ModEvents.Raise(Changed, "CasinoFeature.Changed");
		}

		private static IslandState StateOf(IslandGrid grid)
		{
			if (!states.TryGetValue(grid, out IslandState s)) states[grid] = s = new IslandState();
			return s;
		}

		// ------------------------------------------------------------------ the faces (Wheel.Build)

		/// <summary>The 20 faces clockwise from the top, made from the rules (cached per rule values).</summary>
		public static Outcome[] Faces
		{
			get
			{
				int j = JackpotPercent, w = WinPercent, b = BadPercent, c = CatastrophePercent;
				string key = j + "|" + w + "|" + b + "|" + c;
				if (faces != null && key == facesFor) return faces;
				facesFor = key;
				return faces = Build(j / 5, w / 5, b / 5, c / 5);
			}
		}

		/// <summary>Wheel.Build of the mod, step for step (doubles, the same sort keys; ties only between equal outcomes).</summary>
		public static Outcome[] Build(int jackpot, int win, int bad, int catastrophe)
		{
			const int n = 20;
			int[] counts = { Math.Max(0, jackpot), Math.Max(0, win), Math.Max(0, bad), Math.Max(0, catastrophe) };
			int[] order = { 1, 3, 0 };
			while (counts[0] + counts[1] + counts[2] + counts[3] > n)
			{
				int big = 2; // ties: bad, win, catastrophe, jackpot give back first
				foreach (int k in order)
					if (counts[k] > counts[big]) big = k;
				counts[big]--;
			}
			int nothing = n - counts[0] - counts[1] - counts[2] - counts[3];
			List<(double pos, int order, Outcome what)> items = new List<(double, int, Outcome)>(n);
			void Spread(int count, double offset, int ord, Func<int, Outcome> what)
			{
				for (int k = 0; k < count; k++) items.Add((((k + 0.5) * n / count + offset) % n, ord, what(k)));
			}
			Spread(counts[3], n / 2.0, 0, _ => Outcome.Catastrophe);
			Spread(counts[0], 0.0, 1, _ => Outcome.Jackpot);
			Spread(counts[1], 2.5, 2, k => k % 3 == 1 ? Outcome.Each : Outcome.Gold);
			Spread(counts[2], 1.2, 3, k => k % 2 == 0 ? Outcome.Robbers : Outcome.Fire);
			Spread(nothing, 0.5, 4, _ => Outcome.Nothing);
			items.Sort((a, b) => a.pos != b.pos ? a.pos.CompareTo(b.pos) : a.order.CompareTo(b.order));
			Outcome[] result = new Outcome[n];
			for (int i = 0; i < n; i++) result[i] = items[i].what;
			return result;
		}

		/// <summary>The chance of the kinds in % (5 per face), from the faces really on the wheel.</summary>
		public static int Percent(params Outcome[] kinds)
		{
			Outcome[] f = Faces;
			int count = 0;
			for (int i = 0; i < f.Length; i++)
				if (Array.IndexOf(kinds, f[i]) >= 0) count++;
			return count * 100 / f.Length;
		}

		/// <summary>Wheel.FaceOf: the face a seed gives (uint arithmetic).</summary>
		public static int FaceOf(uint seed)
		{
			uint h = unchecked(seed * 2654435761u);
			h ^= h >> 15;
			h = unchecked(h * 2246822519u);
			h ^= h >> 13;
			return (int)(h % (uint)Faces.Length);
		}

		public static uint NextSeed(uint seed, uint k) => unchecked(seed * 747796405u + k * 2891336453u);

		private static bool Due(IslandState state, int turn) => state.Pending >= 0 && state.Pending < turn;

		// ------------------------------------------------------------------ building rules (CanBuildType / Unlocked postfixes, build bar)

		/// <summary>BuildData.CanBuildType, after the game said yes, for the Casino: only while the rule is on, a human's island, with a University.</summary>
		public static bool CanBuild(Island island)
		{
			if (!On) return false;
			if (island == null || island.Owner == null || island.Owner.IsAI) return false;
			return island.grid != null && CasinoType.HasUniversity(island.grid);
		}

		/// <summary>BuildInterface.InitBuildingButtons: the Casino button while the rule is on (appended), else none.</summary>
		public static BuildingType[] BuildBar(BuildingType[] list)
		{
			BuildingType type = CasinoType.Type;
			if (list == null || type == null) return list;
			int at = Array.IndexOf(list, type);
			bool want = On;
			if (want == (at >= 0)) return list;
			BuildingType[] changed = new BuildingType[want ? list.Length + 1 : list.Length - 1];
			int n = 0;
			for (int i = 0; i < list.Length; i++)
				if (i != at) changed[n++] = list[i];
			if (want) changed[n] = type;
			return changed;
		}

		// ------------------------------------------------------------------ 1. the spin (build action 1, every computer that applies it)

		private static bool Spin(BuildData data, int casinoId)
		{
			if (!On) return false;
			Island island = data.Island;
			IslandGrid grid = island != null ? island.grid : null;
			Statistics stats = island != null ? island.statistics : null;
			GameState game = data.GameState;
			if (grid == null || stats == null || game == null || island.Owner == null || island.Owner.IsAI) return false;
			if (!CasinoType.IsCasino(grid, casinoId)) return false;
			int turn = game.TurnCounter;
			IslandState state = StateOf(grid);
			if (state.Pending >= 0 || turn - state.LastSpin < Cooldown) return false;
			int stake = Stake;
			if (stats.Storage.stored.gold < stake) return false;
			ResourceAmount cost = default;
			cost.gold = stake;
			stats.RemoveResource(cost);
			state.LastSpin = turn;
			state.Pending = turn;
			DevLog.Info($"[Mods] casino turn {turn}: {island.Owner.UserName} spun the wheel ({stake} gold); it turns in the next disasters phase");
			ModEvents.Raise(Changed, "CasinoFeature.Changed");
			return true;
		}

		/// <summary>Plans a spin on the local island's Casino (the window's button). False when refused.</summary>
		public static bool PlanSpin(BuildData data)
		{
			if (data == null || ModMatch.Phase != MatchPhase.Build) return false;
			int casino = CasinoType.Find(data.Island != null ? data.Island.grid : null);
			return casino >= 0 && ModBuildActions.Plan(data, ModBuildActions.CasinoSpin, casino);
		}

		// ------------------------------------------------------------------ 2. host: the face's disasters (RandomOccurrences postfix)

		/// <summary>DisastersPhase.RandomOccurrences (host), after the game's sort: the wheel's disasters appended at the end.</summary>
		public static DisasterOccurrence[] AddWheelDisasters(GameState game, Disasters disasters, DisasterOccurrence[] list)
		{
			if (!On || list == null || states.Count == 0 || game == null || disasters == null) return list;
			try
			{
				int turn = game.TurnCounter;
				List<DisasterOccurrence> added = null;
				List<Player> players = game.Players;
				for (int i = 0; i < players.Count; i++)
				{
					Player owner = players[i];
					IslandGrid grid = owner != null && owner.Island != null ? owner.Island.grid : null;
					if (owner == null || grid == null || !states.TryGetValue(grid, out IslandState state) || !Due(state, turn)) continue;
					if (!SeedOf(list, disasters, owner, out uint seed)) continue;
					added ??= new List<DisasterOccurrence>();
					uint k = 1;
					switch (Faces[FaceOf(seed)])
					{
						case Outcome.Jackpot:
							foreach (Player other in Others(game, owner)) added.Add(new DisasterOccurrence(disasters.tsunami, owner, other, NextSeed(seed, k++)));
							break;
						case Outcome.Robbers:
							List<Player> others = Others(game, owner);
							if (others.Count > 0) added.Add(new DisasterOccurrence(disasters.robbers, others[(int)((seed >> 7) % (uint)others.Count)], owner, NextSeed(seed, k++)));
							break;
						case Outcome.Fire:
							added.Add(new DisasterOccurrence(disasters.fire, owner, owner, NextSeed(seed, k++)));
							break;
						case Outcome.Catastrophe:
							added.Add(new DisasterOccurrence(disasters.tsunami, owner, owner, NextSeed(seed, k++)));
							added.Add(new DisasterOccurrence(disasters.meteorite, owner, owner, NextSeed(seed, k++)));
							break;
					}
				}
				if (added == null || added.Count == 0) return list;
				DisasterOccurrence[] longer = new DisasterOccurrence[list.Length + added.Count];
				Array.Copy(list, longer, list.Length);
				for (int i = 0; i < added.Count; i++) longer[list.Length + i] = added[i];
				DevLog.Info($"[Mods] casino turn {turn}: the wheel added {added.Count} disaster(s)");
				return longer;
			}
			catch (Exception e)
			{
				Debug.LogError("[Mods] casino (disasters): " + e);
				return list;
			}
		}

		/// <summary>Other players: not the spinner, not defeated, of another team (Team.Different), in the game's player order.</summary>
		private static List<Player> Others(GameState game, Player owner)
		{
			List<Player> list = new List<Player>();
			List<Player> players = game.Players;
			for (int i = 0; i < players.Count; i++)
			{
				Player other = players[i];
				if (other == null || other == owner || other.IsDefeated || !Team.Different(other, owner)) continue;
				list.Add(other);
			}
			return list;
		}

		/// <summary>The seed of the island's Starvation entry (every island gets one every turn).</summary>
		private static bool SeedOf(DisasterOccurrence[] list, Disasters disasters, Player owner, out uint seed)
		{
			seed = 0;
			Disaster starvation = disasters.starvation;
			for (int i = 0; i < list.Length; i++)
			{
				DisasterOccurrence o = list[i];
				if (o == null || o.Disaster == null || o.Disaster != starvation) continue;
				Player target = o.Target;
				if (target != null && target == owner)
				{
					seed = o.Seed;
					return true;
				}
			}
			return false;
		}

		// ------------------------------------------------------------------ 3. every computer: the face, the winnings, the hold

		/// <summary>
		/// DisastersPhase.ExecuteOccurrences prefix (not for a released replay): the faces and the winnings. Returns true when the local player's
		/// wheel holds the game's disasters (the caller returns; <see cref="Release"/> runs them).
		/// </summary>
		public static bool BeforeExecute(DisastersPhase phase, GameState game, Disasters disasters, DisasterOccurrence[] list, Action onEnd)
		{
			int localFace = -1;
			Outcome localOutcome = Outcome.Nothing;
			try
			{
				if (!On || list == null || states.Count == 0 || game == null || disasters == null) return false;
				int turn = game.TurnCounter;
				List<Player> players = game.Players;
				for (int i = 0; i < players.Count; i++)
				{
					Player owner = players[i];
					Island island = owner != null ? owner.Island : null;
					IslandGrid grid = island != null ? island.grid : null;
					if (owner == null || grid == null || !states.TryGetValue(grid, out IslandState state) || !Due(state, turn)) continue;
					state.Pending = -1;
					if (!SeedOf(list, disasters, owner, out uint seed)) continue;
					int face = FaceOf(seed);
					Outcome outcome = Faces[face];
					state.Face = face;
					state.FaceTurn = turn;
					Statistics stats = island.statistics;
					if (outcome == Outcome.Gold && stats != null)
					{
						ResourceAmount win = default;
						win.gold = WinGold;
						stats.AddResource(win);
					}
					else if (outcome == Outcome.Each && stats != null)
					{
						int e = WinEach;
						ResourceAmount win = default;
						win.food = e;
						win.wood = e;
						win.stone = e;
						win.gold = e;
						win.hammer = e;
						win.military = e;
						stats.AddResource(win);
					}
					DevLog.Info($"[Mods] casino turn {turn}: {owner.UserName}'s wheel stopped on face {face}: {outcome}");
					if (owner == Player.LocalPlayer)
					{
						localFace = face;
						localOutcome = outcome;
					}
				}
			}
			catch (Exception e) { Debug.LogError("[Mods] casino (wheel): " + e); }
			ModEvents.Raise(Changed, "CasinoFeature.Changed");
			if (localFace < 0 || LocalResult == null) return false;
			heldPhase = phase;
			heldList = list;
			heldEnd = onEnd;
			try { LocalResult(localFace, localOutcome); }
			catch (Exception e)
			{
				Debug.LogError("[Mods] casino (wheel window): " + e);
				Release();
			}
			return true;
		}

		/// <summary>The wheel has stopped (or could not be shown): the game's disasters run now.</summary>
		public static void Release()
		{
			DisastersPhase phase = heldPhase;
			if (phase == null) return;
			DisasterOccurrence[] list = heldList;
			Action end = heldEnd;
			heldPhase = null;
			heldList = null;
			heldEnd = null;
			if (!ModLobby.MatchRunning) return; // the match ended while the wheel turned
			try { phase.ReplayHeldOccurrences(list, end); }
			catch (Exception e) { Debug.LogError("[Mods] casino: the held disasters could not run: " + e); }
		}

		public static bool Holding => heldPhase != null;

		/// <summary>(a spin waits for its face, the first turn of the next spin, the last face, the disasters phase it came in).</summary>
		public static (bool pending, int nextTurn, int face, int faceTurn) StateFor(Island island)
		{
			if (island == null || island.grid == null || !states.TryGetValue(island.grid, out IslandState s)) return (false, 0, -1, -1);
			return (s.Pending >= 0, s.LastSpin + Cooldown, s.Face, s.FaceTurn);
		}

		// ------------------------------------------------------------------ the wheel button while a Casino is selected (CasinoPanel)

		private static GameObject selectionPanel;

		/// <summary>True while a Casino is selected in the build phase: the research button opens the wheel.</summary>
		public static bool WheelButtonActive { get; private set; }

		public static StructuredText WheelTooltip => ModRows.Raw(BuiltInTexts.T(BuiltInMods.Casino, "window.title"));

		/// <summary>BuildInterface.InitBuildingButtons end: the Casino's empty panel (the game switches it on while a Casino is selected).</summary>
		public static void AddSelectionPanel(BuildInterface build, BuildingInformation info)
		{
			if (info == null || CasinoType.Type == null) return;
			if (selectionPanel == null)
			{
				GameObject holder = new GameObject("Casino holder");
				holder.SetActive(false);
				GameObject go = new GameObject("Casino", typeof(RectTransform));
				go.transform.SetParent(holder.transform, false);
				SpecializedPanel panel = go.AddComponent<SpecializedPanel>();
				go.AddComponent<CasinoSelected>();
				info.AddSpecializedPanel(CasinoType.Type, panel);
				UnityEngine.Object.Destroy(holder);
				selectionPanel = go;
			}
			else
			{
				info.AddSpecializedPanel(CasinoType.Type, selectionPanel.GetComponent<SpecializedPanel>());
			}
		}

		internal static void Selected(bool on)
		{
			if (WheelButtonActive == on) return;
			WheelButtonActive = on;
			BuildInterface build = BuildInterface.Shown;
			if (build == null) return;
			if (on) build.SetResearchButtonLook(CasinoUi.WheelIcon(), WheelTooltip);
			else build.RestoreResearchButtonLook();
		}

		public static void OpenWheel() => CasinoUi.OpenWheel();
	}

	/// <summary>On the Casino's empty panel: the game shows that panel while a Casino is selected.</summary>
	public sealed class CasinoSelected : MonoBehaviour
	{
		private void OnEnable() => CasinoFeature.Selected(true);

		private void OnDisable() => CasinoFeature.Selected(false);
	}
}
