using System;
using System.Collections;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using MLAPI.Messaging;
using UnityEngine;
using UnityEngine.Assertions;
using Utility;

namespace DiceKingdoms.Game
{
	// Disasters phase. Host (ApplyChanges): RandomOccurrences draws everything from GameState.random (one seed
	// per occurrence, target shuffles, final player shuffle) and broadcasts the list (ExecuteOccurrencesRPC); every
	// machine plays the same list (lock-step: each occurrence draws only from Random(seed)). Delays (ms since the sync) only
	// pace the playback; when it ends the client acknowledges disastersEnd and the host, once every client has, sets
	// every island's disaster points to 0 and finishes (island sync).
	public class DisastersPhase : TurnPhase<DisastersData, DisastersIslandState>
	{
		// Plays enumerables of delays: waitUntilTime = time (ms) of the next step, finished once nothing is left.
		private abstract class DelayExecutor
		{
			public class Empty : DelayExecutor
			{
				public override void Step()
				{
					finished = true;
				}
			}

			public class FromEnumerable : DelayExecutor
			{
				private readonly IEnumerator<int> delays;

				public FromEnumerable(IEnumerable<int> delays)
				{
					this.delays = delays.GetEnumerator();
				}

				public override void Step()
				{
					if (!delays.MoveNext())
					{
						finished = true;
						delays.Dispose();
						return;
					}
					waitUntilTime += delays.Current;
				}
			}

			// Runs its executors one after another; the next one starts at the previous one's last time.
			public class Sequential : DelayExecutor
			{
				private int index;

				private readonly DelayExecutor[] executors;

				private DelayExecutor Current => executors[index];

				public Sequential(DelayExecutor[] executors)
				{
					this.executors = executors;
					index = -1;
				}

				public override void Step()
				{
					if (index < 0 || Current.finished)
					{
						index++;
						if (index >= executors.Length)
						{
							finished = true;
							return;
						}
						Current.Start(waitUntilTime);
					}
					DelayExecutor current = Current;
					current.Step();
					waitUntilTime = current.waitUntilTime;
				}
			}

			// Runs its executors side by side: each step advances every unfinished executor due now (array order).
			public class Parallel : DelayExecutor
			{
				private readonly DelayExecutor[] executors;

				public Parallel(DelayExecutor[] executors)
				{
					this.executors = executors;
				}

				public override void Start(int time)
				{
					waitUntilTime = time;
					for (int i = 0; i < executors.Length; i++)
					{
						executors[i].Start(time);
					}
				}

				public override void Step()
				{
					for (int i = 0; i < executors.Length; i++)
					{
						DelayExecutor executor = executors[i];
						if (!executor.finished && executor.waitUntilTime == waitUntilTime)
						{
							executor.Step();
						}
					}
					bool anyRunning = false;
					int next = int.MaxValue;
					for (int i = 0; i < executors.Length; i++)
					{
						DelayExecutor executor = executors[i];
						if (!executor.finished)
						{
							anyRunning = true;
							next = Math.Min(next, executor.waitUntilTime);
						}
					}
					if (anyRunning)
					{
						waitUntilTime = next;
						return;
					}
					finished = true;
				}
			}

			public int waitUntilTime;

			public bool finished;

			public virtual void Start(int time)
			{
				waitUntilTime = time;
			}

			public abstract void Step();

			public void ExecuteUpToTime(int time)
			{
				Assert.IsFalse(finished);
				while (!finished && waitUntilTime <= time)
				{
					Step();
				}
			}
		}

		// Original focus flight durations (s) and waits (ms).
		private const float FOCUS_DURATION = 0.8f;

		private const float RESET_FOCUS_DURATION = 0.5f;

		private const int FOCUS_WAIT = 500;

		private const int GROUP_END_WAIT = 1000;

		private const int RESET_FOCUS_WAIT = 400;

		private static readonly int[] GroupEndWait = { GROUP_END_WAIT };

		private static readonly Action NoOp = () => { };

		[SerializeField]
		[Header("References")]
		private Acknowledgeable disastersEnd;

		[SerializeField]
		private Disasters disasters;

		private DisasterOccurrence[] occurrencesSnapshot;

		// Rebuild: found once (original: FindObjectOfType at every playback).
		private CameraMovement cameraMovement;

		private readonly List<(Player target, List<DisasterOccurrence> occurrences)> smallGroups = new List<(Player, List<DisasterOccurrence>)>();

		private readonly List<(Player target, List<DisasterOccurrence> occurrences)> importantGroups = new List<(Player, List<DisasterOccurrence>)>();

		[ClientRPC]
		private void ExecuteOccurrencesRPC(DisasterOccurrence[] occurrences)
		{
			if (!IsServer)
			{
				ExecuteOccurrences(occurrences, NoOp);
			}
		}

		// Every machine. Small disasters (all but tornado, tsunami, meteorite): camera to the local island (defeated:
		// the first group's target), 500 ms, then one sequence per target island, all side by side. Then each target
		// island of the important ones in turn: camera there, 500 ms, its disasters one after another, 1000 ms. Then
		// the camera flies back home (released on arrival; defeated: released at once), 400 ms. Then acknowledge.
		private void ExecuteOccurrences(DisasterOccurrence[] occurrences, Action onEnd)
		{
			// Built-in Casino 1.0.2: the wheels' faces and winnings on every computer; the spinner's screen holds the disasters until its
			// wheel stops (the mod's ExecuteOccurrences prefix; a released replay skips it).
			if (!replayingHeld && DiceKingdoms.Mods.CasinoFeature.BeforeExecute(this, GameState, disasters, occurrences, onEnd))
			{
				return;
			}
			occurrencesSnapshot = occurrences;
			if (IsServer)
			{
				InvokeClientRpcOnEveryone(ExecuteOccurrencesRPC, occurrences);
				disastersEnd.Reset();
				disastersEnd.onAcknowledged = onEnd;
			}
			if (cameraMovement == null)
			{
				cameraMovement = FindObjectOfType<CameraMovement>();
			}
			smallGroups.Clear();
			importantGroups.Clear();
			for (int i = 0; i < occurrences.Length; i++)
			{
				DisasterOccurrence occurrence = occurrences[i];
				AddToGroups(IsImportant(occurrence) ? importantGroups : smallGroups, occurrence);
			}

			DelayExecutor small;
			if (smallGroups.Count < 1)
			{
				small = new DelayExecutor.Empty();
			}
			else
			{
				Player local = Player.LocalPlayer;
				Player focusPlayer = local == null || local.IsDefeated ? smallGroups[0].target : local;
				DelayExecutor[] perTarget = new DelayExecutor[smallGroups.Count];
				for (int g = 0; g < smallGroups.Count; g++)
				{
					List<DisasterOccurrence> group = smallGroups[g].occurrences;
					DelayExecutor[] steps = new DelayExecutor[group.Count];
					for (int i = 0; i < group.Count; i++)
					{
						steps[i] = new DelayExecutor.FromEnumerable(Execute(group[i]));
					}
					perTarget[g] = new DelayExecutor.Sequential(steps);
				}
				small = new DelayExecutor.Sequential(new DelayExecutor[]
				{
					new DelayExecutor.FromEnumerable(Focus(focusPlayer)),
					new DelayExecutor.Parallel(perTarget)
				});
			}

			DelayExecutor important;
			if (importantGroups.Count < 1)
			{
				important = new DelayExecutor.Empty();
			}
			else
			{
				int count = 0;
				for (int g = 0; g < importantGroups.Count; g++)
				{
					count += importantGroups[g].occurrences.Count + 2;
				}
				DelayExecutor[] steps = new DelayExecutor[count];
				int s = 0;
				for (int g = 0; g < importantGroups.Count; g++)
				{
					(Player target, List<DisasterOccurrence> group) = importantGroups[g];
					steps[s++] = new DelayExecutor.FromEnumerable(Focus(target));
					for (int i = 0; i < group.Count; i++)
					{
						steps[s++] = new DelayExecutor.FromEnumerable(Execute(group[i]));
					}
					steps[s++] = new DelayExecutor.FromEnumerable(GroupEndWait);
				}
				important = new DelayExecutor.Sequential(steps);
			}

			DelayExecutor executor = new DelayExecutor.Sequential(new DelayExecutor[]
			{
				small,
				important,
				new DelayExecutor.FromEnumerable(ResetFocus())
			});
			smallGroups.Clear();
			importantGroups.Clear();
			StartCoroutine(Routine(executor));
		}

		private bool replayingHeld;

		// Built-in Casino: the held list runs now (the wheel stopped), as the game would have run it.
		public void ReplayHeldOccurrences(DisasterOccurrence[] occurrences, Action onEnd)
		{
			replayingHeld = true;
			try
			{
				ExecuteOccurrences(occurrences, onEnd ?? NoOp);
			}
			finally
			{
				replayingHeld = false;
			}
		}

		// Consecutive occurrences with the same target form one group (list order kept).
		private static void AddToGroups(List<(Player target, List<DisasterOccurrence> occurrences)> groups, DisasterOccurrence occurrence)
		{
			Player target = occurrence.Target;
			if (groups.Count < 1 || groups[groups.Count - 1].target != target)
			{
				groups.Add((target, new List<DisasterOccurrence>()));
			}
			groups[groups.Count - 1].occurrences.Add(occurrence);
		}

		private bool IsImportant(DisasterOccurrence occurrence)
		{
			Disaster disaster = occurrence.Disaster;
			return disaster == disasters.tornado || disaster == disasters.tsunami || disaster == disasters.meteorite;
		}

		// One 0 delay first; a target defeated by then is skipped.
		private IEnumerable<int> Execute(DisasterOccurrence occurrence)
		{
			yield return 0;
			if (occurrence.Target.IsDefeated)
			{
				yield break;
			}
			foreach (int delay in occurrence.Execute(GameState))
			{
				yield return delay;
			}
		}

		private IEnumerable<int> Focus(Player player)
		{
			yield return 0;
			Island island = GameState.Island(player);
			if (cameraMovement != null && island != null)
			{
				cameraMovement.focus = new CameraMovement.Focus(island.grid, FOCUS_DURATION, false);
			}
			yield return FOCUS_WAIT;
		}

		private IEnumerable<int> ResetFocus()
		{
			yield return 0;
			Player local = Player.LocalPlayer;
			if (local != null && !local.IsDefeated)
			{
				Island island = Interface?.PhaseData?.Island;
				if (island == null)
				{
					yield break;
				}
				if (cameraMovement != null)
				{
					cameraMovement.focus = new CameraMovement.Focus(island.grid, RESET_FOCUS_DURATION, true);
				}
				yield return RESET_FOCUS_WAIT;
			}
			else if (cameraMovement != null)
			{
				cameraMovement.focus = null;
			}
		}

		// Steps everything due at the network time since the sync (ms), then sleeps until the next due time; the
		// local player acknowledges once all is played.
		private IEnumerator Routine(DelayExecutor executor)
		{
			executor.Start(0);
			while (!executor.finished)
			{
				executor.ExecuteUpToTime((int)(TimeSinceSync * 1000f));
				do
				{
					yield return null;
				}
				while (TimeSinceSync * 1000f < executor.waitUntilTime);
			}
			Player local = Player.LocalPlayer;
			if (local != null)
			{
				local.Acknowledge(disastersEnd);
			}
		}

		// The strongest disaster whose threshold (>= 0) the points reach; count = 1, or with Multi-meteor for the
		// meteorite: points - threshold + 1. Null (count 0) when none.
		public Disaster Disaster(int disasters, out int count)
		{
			Disaster[] values = this.disasters.Values;
			for (int i = values.Length - 1; i >= 0; i--)
			{
				Disaster disaster = values[i];
				if (disaster.threshold >= 0 && disaster.threshold <= disasters)
				{
					count = GameState.LobbySettings.MultiMeteor && disaster == this.disasters.meteorite
						? disasters - disaster.threshold + 1
						: 1;
					return disaster;
				}
			}
			count = 0;
			return null;
		}

		// Host. GameState.random order: per island (islands order): NextSeed for its starvation; then per occurrence of
		// its disaster (count times): forced disaster (cheat) or self-hitting disaster -> NextSeed; else Shuffle of the
		// list of other islands (different team, not defeated), then NextSeed per target for the first affectedOthers.
		// Finally Shuffle of a copy of the players; occurrences stably sorted by (shuffled index of the target,
		// threshold < 0, disaster index).
		private DisasterOccurrence[] RandomOccurrences()
		{
			GameState gameState = GameState;
			List<DisasterOccurrence> occurrences = new List<DisasterOccurrence>();
			List<Island> targets = new List<Island>();
			foreach (Island island in gameState.islands)
			{
				Player owner = island.Owner;
				occurrences.Add(new DisasterOccurrence(disasters.starvation, owner, owner, gameState.random.NextSeed()));
				Disaster disaster = Disaster(island.statistics.Storage.stored.disaster, out int count);
				for (int i = 0; i < count; i++)
				{
					Disaster forced = Cheats.ForcedDisaster();
					if (forced != null)
					{
						occurrences.Add(new DisasterOccurrence(forced, owner, owner, gameState.random.NextSeed()));
						continue;
					}
					if (disaster.affectedOthers < 1)
					{
						occurrences.Add(new DisasterOccurrence(disaster, owner, owner, gameState.random.NextSeed()));
						continue;
					}
					targets.Clear();
					foreach (Island other in gameState.islands)
					{
						Player otherOwner = other.Owner;
						if (Team.Different(otherOwner, owner) && !otherOwner.IsDefeated)
						{
							targets.Add(other);
						}
					}
					gameState.random.Shuffle(targets);
					int sent = 0;
					for (int t = 0; t < targets.Count; t++)
					{
						occurrences.Add(new DisasterOccurrence(disaster, owner, targets[t].Owner, gameState.random.NextSeed()));
						sent++;
						if (sent == disaster.affectedOthers)
						{
							break;
						}
					}
				}
			}

			List<Player> players = new List<Player>(gameState.Players);
			gameState.random.Shuffle(players);
			int n = occurrences.Count;
			(int target, bool negative, int index)[] keys = new (int, bool, int)[n];
			DisasterOccurrence[] sorted = new DisasterOccurrence[n];
			Disaster[] values = disasters.Values;
			for (int i = 0; i < n; i++)
			{
				DisasterOccurrence occurrence = occurrences[i];
				keys[i] = (players.IndexOf(occurrence.Target), occurrence.Disaster.threshold < 0, Array.IndexOf(values, occurrence.Disaster));
				sorted[i] = occurrence;
			}
			// Stable insertion sort (OrderBy is stable).
			for (int i = 1; i < n; i++)
			{
				(int, bool, int) key = keys[i];
				DisasterOccurrence occurrence = sorted[i];
				int j = i - 1;
				while (j >= 0 && keys[j].CompareTo(key) > 0)
				{
					keys[j + 1] = keys[j];
					sorted[j + 1] = sorted[j];
					j--;
				}
				keys[j + 1] = key;
				sorted[j + 1] = occurrence;
			}
			// Built-in Casino 1.0.2: the wheels' disasters at the end of the sorted list (the mod's RandomOccurrences postfix).
			return DiceKingdoms.Mods.CasinoFeature.AddWheelDisasters(gameState, disasters, sorted);
		}

		public override void Reset()
		{
			occurrencesSnapshot = null;
			disastersEnd.Clear();
		}

		// Host. A restored phase replays its stored list instead of drawing a new one.
		protected override void ApplyChanges(Action done)
		{
			DisasterOccurrence[] occurrences = occurrencesSnapshot ?? RandomOccurrences();
			ExecuteOccurrences(occurrences, () =>
			{
				foreach (Island island in GameState.islands)
				{
					Statistics statistics = island.statistics;
					ResourceAmount points = default;
					points.disaster = statistics.Storage.stored.disaster;
					statistics.RemoveResource(points);
				}
				done();
			});
		}

		public override void Rejoin(Player player)
		{
			base.Rejoin(player);
			if (State != PhaseState.SYNC)
			{
				return;
			}
			disastersEnd.Rejoin(player.InitialOwnerId);
			InvokeClientRpcOnClient(ExecuteOccurrencesRPC, player.InitialOwnerId, occurrencesSnapshot);
		}

		public override void Exit()
		{
			base.Exit();
			StopAllCoroutines();
		}
	}
}
