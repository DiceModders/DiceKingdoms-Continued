#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using DiceKingdoms.Game;
using DiceKingdoms.Mods;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace DiceKingdoms.Meta
{
	// The game's own largest systems as profiler markers (development builds and the editor only).
	// "DK.Network" is in MLAPI's NetworkingManager.
	public static class SpeedMarkers
	{
		public static readonly ProfilerMarker Phase = new ProfilerMarker("DK.Phase");

		public static readonly ProfilerMarker Results = new ProfilerMarker("DK.Results");

		public static readonly ProfilerMarker AI = new ProfilerMarker("DK.AI");

		public static readonly ProfilerMarker Combat = new ProfilerMarker("DK.Combat");

		public static readonly ProfilerMarker Units = new ProfilerMarker("DK.Units");

		public static readonly ProfilerMarker Island = new ProfilerMarker("DK.Island");

		public static readonly ProfilerMarker Ships = new ProfilerMarker("DK.Ships");
	}

	// Development builds only: a file that shows where the time of a match goes. Starts by itself and writes
	// persistentDataPath\speed-<date>.csv (the last 5 are kept): one "second" row per second (values per frame are
	// averages) and one "slow" row for every frame over 25 ms that also took over twice the recent average.
	// Markers and counters are read for the frame that just ended: at the start of frame N they hold frame N-1, and
	// so does the time between the two frame starts.
	[DefaultExecutionOrder(-32000)]
	public sealed class SpeedLog : MonoBehaviour
	{
		public readonly struct Marker
		{
			// Several markers in a row with the same column are added up.
			public readonly string column;

			// The column this time is a part of; empty: may happen anywhere.
			public readonly string parent;

			public readonly string category;

			public readonly string name;

			// Main thread only, or the sum of all threads.
			public readonly bool allThreads;

			public Marker(string column, string parent, string category, string name, bool allThreads = false)
			{
				this.column = column;
				this.parent = parent;
				this.category = category;
				this.name = name;
				this.allThreads = allThreads;
			}
		}

		public static readonly Marker[] Markers =
		{
			new Marker("loop", "", "PlayerLoop", "PlayerLoop"),
			new Marker("wait_frame", "loop", "VSync", "TimeUpdate.WaitForLastPresentationAndUpdateTime"),
			new Marker("loading", "loop", "PlayerLoop", "EarlyUpdate.UpdatePreloading"),
			new Marker("input", "loop", "PlayerLoop", "PreUpdate.NewInputUpdate"),
			new Marker("physics", "loop", "PlayerLoop", "FixedUpdate.PhysicsFixedUpdate"),
			new Marker("update", "loop", "PlayerLoop", "Update.ScriptRunBehaviourUpdate"),
			new Marker("coroutines", "loop", "PlayerLoop", "Update.ScriptRunDelayedDynamicFrameRate"),
			new Marker("coroutines", "loop", "PlayerLoop", "Update.ScriptRunDelayedTasks"),
			new Marker("animation", "loop", "PlayerLoop", "PreLateUpdate.DirectorUpdateAnimationBegin"),
			new Marker("animation", "loop", "PlayerLoop", "PreLateUpdate.DirectorUpdateAnimationEnd"),
			new Marker("late_update", "loop", "PlayerLoop", "PreLateUpdate.ScriptRunBehaviourLateUpdate"),
			new Marker("particles", "loop", "PlayerLoop", "PreLateUpdate.ParticleSystemBeginUpdateAll"),
			new Marker("particles", "loop", "PlayerLoop", "PostLateUpdate.ParticleSystemEndUpdateAll"),
			new Marker("ui", "loop", "PlayerLoop", "PostLateUpdate.PlayerUpdateCanvases"),
			new Marker("ui_layout", "ui", "UI Layout", "Layout"),
			new Marker("ui_text", "ui", "Scripts", "TMP.GenerateText"),
			new Marker("ui_batches", "ui", "UI Render", "UGUI.Rendering.UpdateBatches"),
			new Marker("render", "loop", "Scripts", "Inl_UniversalRenderTotal"),
			new Marker("render_record", "render", "Scripts", "Inl_RecordRenderGraph"),
			new Marker("render_execute", "render", "Scripts", "Inl_ExecuteRenderGraph"),
			new Marker("render_submit", "render", "Scripts", "Inl_ScriptableRenderContext.Submit"),
			new Marker("wait_gpu", "", "Render", "Gfx.WaitForPresentOnGfxThread"),
			new Marker("gc", "", "GC", "GC.Collect", true),
			new Marker("gc", "", "GC", "GarbageCollector.CollectIncremental", true),
			new Marker("jit", "", "Loading", "Mono.JIT"),
			new Marker("instantiate", "", "Loading", "Instantiate.Produce"),
			new Marker("instantiate", "", "Loading", "Instantiate.Copy"),
			new Marker("instantiate", "", "Loading", "Instantiate.Awake"),
			new Marker("activate", "", "Scripts", "GameObject.Activate"),
			new Marker("shader", "", "Render", "Shader.CreateGPUProgram", true),
			new Marker("dk_network", "update", "Scripts", "DK.Network"),
			new Marker("dk_phase", "update", "Scripts", "DK.Phase"),
			new Marker("dk_results", "", "Scripts", "DK.Results"),
			new Marker("dk_ai", "dk_phase", "Scripts", "DK.AI"),
			new Marker("dk_combat", "coroutines", "Scripts", "DK.Combat"),
			new Marker("dk_units", "update", "Scripts", "DK.Units"),
			new Marker("dk_island", "", "Scripts", "DK.Island"),
			new Marker("dk_ships", "", "Scripts", "DK.Ships")
		};

		private const string FILE_PATTERN = "speed-????-??-??_??-??-??.csv";

		private const int KEEP_FILES = 5;

		private const double SLOW_MS = 25.0;

		private const double SLOW_FACTOR = 2.0;

		// Frames of the running average, and frames at the start that are never "slow".
		private const int AVERAGE_FRAMES = 60;

		private const int WARMUP_FRAMES = 10;

		private const double FLUSH_SECONDS = 5.0;

		// Markers of code that has not run yet do not exist; the ones still missing after this time are listed.
		private const double MISSING_SECONDS = 60.0;

		private const string COLUMNS = "row,time_s,scene,turn,phase,state,players,islands,time_scale,frames,fps,frame_ms,worst_ms,"
			+ "main_ms,main_worst_ms,present_wait_ms,render_thread_ms,render_thread_worst_ms,gpu_ms,gpu_worst_ms,"
			+ "garbage_kb,garbage_worst_kb,batches,setpass,triangles,shadow_casters,memory_mb,gc_memory_mb,system_memory_mb,"
			+ "width,height,vsync,fps_limit,focused,log_ms,log_worst_ms";

		// Read every frame, averaged per second.
		private static readonly string[] FrameCounters =
		{
			"Memory/GC Allocated In Frame", "Render/Batches Count", "Render/SetPass Calls Count", "Render/Triangles Count",
			"Render/Shadow Casters Count"
		};

		// Read when a row is written.
		private static readonly string[] MemoryCounters =
		{
			"Memory/Total Used Memory", "Memory/GC Used Memory", "Memory/System Used Memory"
		};

		private const int GARBAGE = 0;

		private const ProfilerRecorderOptions OPTIONS = ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.WrapAroundWhenCapacityReached
			| ProfilerRecorderOptions.SumAllSamplesInFrame;

		private readonly ProfilerRecorder[] markers = new ProfilerRecorder[Markers.Length];

		private readonly bool[] markerFound = new bool[Markers.Length];

		private readonly long[] markerLast = new long[Markers.Length];

		private readonly double[] markerSum = new double[Markers.Length];

		private readonly ProfilerRecorder[] counters = new ProfilerRecorder[FrameCounters.Length];

		private readonly long[] counterLast = new long[FrameCounters.Length];

		private readonly double[] counterSum = new double[FrameCounters.Length];

		private readonly ProfilerRecorder[] memory = new ProfilerRecorder[MemoryCounters.Length];

		private readonly FrameTiming[] timings = new FrameTiming[1];

		private readonly byte[] buffer = new byte[64 * 1024];

		private int used;

		private FileStream stream;

		private string scene = "";

		private double openTime;

		private double lastFrameStart;

		private double secondStart;

		private double lastFlush;

		private int framesSeen;

		private bool missingListed;

		private double average;

		// The current second.
		private int frames;

		private double worst;

		private double garbageWorst;

		private double logSum;

		private double logWorst;

		private double previousLog;

		private ulong lastTiming;

		private int timingCount;

		private int gpuCount;

		private double mainSum, mainWorst, presentSum, renderSum, renderWorst, gpuSum, gpuWorst;

		// What the match was doing when the frame that just ended began.
		private string phaseBefore = "";

		public string FilePath { get; private set; }

#if DEVELOPMENT_BUILD && !UNITY_EDITOR
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Install()
		{
			GameObject holder = new GameObject("Speed Log");
			DontDestroyOnLoad(holder);
			holder.AddComponent<SpeedLog>().Open(Application.persistentDataPath, Time.unscaledTimeAsDouble);
		}
#endif

		private void Update()
		{
			Tick(Time.unscaledTimeAsDouble);
		}

		private void OnApplicationQuit()
		{
			Close();
		}

		private void OnDestroy()
		{
			Close();
		}

		public void Open(string folder, double now)
		{
			try
			{
				string[] old = Directory.GetFiles(folder, FILE_PATTERN);
				Array.Sort(old, StringComparer.Ordinal);
				for (int i = 0; i <= old.Length - KEEP_FILES; i++)
				{
					File.Delete(old[i]);
				}
				FilePath = Path.Combine(folder, "speed-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv");
				stream = new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.Read, 1);
			}
			catch (Exception e)
			{
				Debug.LogWarning("[SpeedLog] no speed log: " + e.Message);
				enabled = false;
				return;
			}
			// Touch the class so that its markers exist before they are looked up.
			_ = SpeedMarkers.Phase;
			for (int i = 0; i < counters.Length; i++)
			{
				counters[i] = StartCounter(FrameCounters[i]);
			}
			for (int i = 0; i < memory.Length; i++)
			{
				memory[i] = StartCounter(MemoryCounters[i]);
			}
			FindMarkers();
			openTime = lastFrameStart = secondStart = lastFlush = now;
			SceneManager.activeSceneChanged += OnSceneChanged;
			scene = SceneManager.GetActiveScene().name;
			WriteHeader();
			Flush();
			Debug.Log("[SpeedLog] writing " + FilePath);
		}

		public void Close()
		{
			if (stream == null)
			{
				return;
			}
			SceneManager.activeSceneChanged -= OnSceneChanged;
			if (frames > 0)
			{
				WriteSecond(lastFrameStart);
			}
			ListMissing();
			Line("# end");
			Flush();
			stream?.Dispose();
			stream = null;
			for (int i = 0; i < markers.Length; i++)
			{
				markers[i].Dispose();
			}
			for (int i = 0; i < counters.Length; i++)
			{
				counters[i].Dispose();
			}
			for (int i = 0; i < memory.Length; i++)
			{
				memory[i].Dispose();
			}
		}

		// Called at the start of every frame with the time that frame began.
		public void Tick(double now)
		{
			if (stream == null)
			{
				return;
			}
			long begin = Stopwatch.GetTimestamp();
			double frame = (now - lastFrameStart) * 1000.0;
			lastFrameStart = now;
			framesSeen++;
			frames++;
			worst = Math.Max(worst, frame);
			logSum += previousLog;
			logWorst = Math.Max(logWorst, previousLog);
			ReadFrame();
			GameState game = ModMatch.Game;
			string phase = PhaseName(game);
			if (framesSeen > WARMUP_FRAMES && frame > SLOW_MS && frame > average * SLOW_FACTOR)
			{
				WriteSlow(now, frame, game, phase);
			}
			phaseBefore = phase;
			// A single long frame must not hide the ones after it: it counts as twice the average at most.
			average = framesSeen <= WARMUP_FRAMES ? frame : average + (Math.Min(frame, average * 2.0 + 1.0) - average) / AVERAGE_FRAMES;
			if (now - secondStart >= 1.0)
			{
				WriteSecond(now);
				FindMarkers();
				if (!missingListed && now - openTime > MISSING_SECONDS)
				{
					ListMissing();
				}
			}
			if (now - lastFlush >= FLUSH_SECONDS || used > buffer.Length / 2)
			{
				lastFlush = now;
				Flush();
			}
			previousLog = (Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency;
		}

		private static ProfilerRecorder StartCounter(string path)
		{
			int slash = path.IndexOf('/');
			return new ProfilerRecorder(path.Substring(0, slash), path.Substring(slash + 1), 1, OPTIONS);
		}

		private void FindMarkers()
		{
			for (int i = 0; i < Markers.Length; i++)
			{
				if (markerFound[i])
				{
					continue;
				}
				markers[i].Dispose();
				ref readonly Marker marker = ref Markers[i];
				markers[i] = new ProfilerRecorder(marker.category, marker.name, 1, marker.allThreads ? OPTIONS : OPTIONS | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
				markerFound[i] = markers[i].Valid;
			}
		}

		private void ListMissing()
		{
			if (missingListed)
			{
				return;
			}
			missingListed = true;
			for (int i = 0; i < Markers.Length; i++)
			{
				if (!markerFound[i])
				{
					Line("# missing " + Markers[i].column + " = " + Markers[i].name);
				}
			}
		}

		private void ReadFrame()
		{
			for (int i = 0; i < markers.Length; i++)
			{
				if (markerFound[i])
				{
					markerLast[i] = markers[i].LastValue;
					markerSum[i] += markerLast[i];
				}
			}
			for (int i = 0; i < counters.Length; i++)
			{
				counterLast[i] = counters[i].Valid ? counters[i].LastValue : 0L;
				counterSum[i] += counterLast[i];
			}
			garbageWorst = Math.Max(garbageWorst, counterLast[GARBAGE]);

			// Frame timings arrive about four frames late, so only the seconds have them.
			FrameTimingManager.CaptureFrameTimings();
			if (FrameTimingManager.GetLatestTimings(1, timings) == 0 || timings[0].frameStartTimestamp == lastTiming)
			{
				return;
			}
			lastTiming = timings[0].frameStartTimestamp;
			timingCount++;
			mainSum += timings[0].cpuMainThreadFrameTime;
			mainWorst = Math.Max(mainWorst, timings[0].cpuMainThreadFrameTime);
			presentSum += timings[0].cpuMainThreadPresentWaitTime;
			renderSum += timings[0].cpuRenderThreadFrameTime;
			renderWorst = Math.Max(renderWorst, timings[0].cpuRenderThreadFrameTime);
			if (timings[0].gpuFrameTime > 0.0)
			{
				gpuCount++;
				gpuSum += timings[0].gpuFrameTime;
				gpuWorst = Math.Max(gpuWorst, timings[0].gpuFrameTime);
			}
		}

		private static string PhaseName(GameState game)
		{
			if ((object)game == null)
			{
				return "";
			}
			ITurnPhase phase = game.TurnPhase;
			if (phase == null)
			{
				return "Lobby";
			}
			if (ReferenceEquals(phase, game.startPhase))
			{
				return "Start";
			}
			if (ReferenceEquals(phase, game.harvestPhase))
			{
				return "Harvest";
			}
			if (ReferenceEquals(phase, game.disastersPhase))
			{
				return "Disasters";
			}
			if (ReferenceEquals(phase, game.buildPhase))
			{
				return "Build";
			}
			if (ReferenceEquals(phase, game.combatPhase))
			{
				return "Combat";
			}
			return ReferenceEquals(phase, game.winPhase) ? "Win" : "Other";
		}

		private static string StateName(GameState game)
		{
			ITurnPhase phase = (object)game != null ? game.TurnPhase : null;
			if (phase == null)
			{
				return "";
			}
			switch (phase.State)
			{
				case PhaseState.ACTIVE:
					return "active";
				case PhaseState.SYNC:
					return "results";
				default:
					return "inactive";
			}
		}

		private void OnSceneChanged(Scene _, Scene current)
		{
			scene = current.name;
		}

		private void WriteHeader()
		{
			Line("# Dice Kingdoms speed log, format 1");
			Line("# start " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", Unity " + Application.unityVersion + ", build " + Application.version);
			Line("# cpu " + SystemInfo.processorType + ", " + SystemInfo.processorCount + " threads, memory " + SystemInfo.systemMemorySize + " MB");
			Line("# gpu " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsMemorySize + " MB, " + SystemInfo.graphicsDeviceType
				+ ", threads " + SystemInfo.renderingThreadingMode + ", frame timing " + (FrameTimingManager.IsFeatureEnabled() ? "on" : "off"));
			for (int i = 0; i < Markers.Length; i++)
			{
				Line("# marker " + Markers[i].column + " in " + (Markers[i].parent.Length > 0 ? Markers[i].parent : "-") + " = " + Markers[i].name
					+ (Markers[i].allThreads ? " (all threads)" : ""));
			}
			StringBuilder columns = new StringBuilder(COLUMNS);
			for (int i = 0; i < Markers.Length; i++)
			{
				if (i == 0 || Markers[i].column != Markers[i - 1].column)
				{
					columns.Append(',').Append(Markers[i].column);
				}
			}
			Line(columns.ToString());
		}

		private void WriteSecond(double now)
		{
			GameState game = ModMatch.Game;
			double seconds = now - secondStart;
			Cell("second");
			Cell(now - openTime, 2);
			Match(game, null, PhaseName(game));
			Cell(frames);
			Cell(seconds > 0.0 ? frames / seconds : 0.0, 1);
			Cell(seconds * 1000.0 / frames, 2);
			Cell(worst, 2);
			if (timingCount > 0)
			{
				Cell(mainSum / timingCount, 2);
				Cell(mainWorst, 2);
				Cell(presentSum / timingCount, 2);
				Cell(renderSum / timingCount, 2);
				Cell(renderWorst, 2);
			}
			else
			{
				Empty(5);
			}
			if (gpuCount > 0)
			{
				Cell(gpuSum / gpuCount, 2);
				Cell(gpuWorst, 2);
			}
			else
			{
				Empty(2);
			}
			Cell(counterSum[GARBAGE] / frames / 1024.0, 2);
			Cell(garbageWorst / 1024.0, 2);
			for (int i = GARBAGE + 1; i < counterSum.Length; i++)
			{
				Cell((long)(counterSum[i] / frames));
			}
			Machine();
			Cell(logSum / frames, 3);
			Cell(logWorst, 3);
			double sum = 0.0;
			bool found = false;
			for (int i = 0; i < Markers.Length; i++)
			{
				sum += markerSum[i];
				found |= markerFound[i];
				if (i == Markers.Length - 1 || Markers[i + 1].column != Markers[i].column)
				{
					MarkerCell(found, sum / frames);
					sum = 0.0;
					found = false;
				}
			}
			EndRow();

			secondStart = now;
			frames = timingCount = gpuCount = 0;
			worst = garbageWorst = logSum = logWorst = 0.0;
			mainSum = mainWorst = presentSum = renderSum = renderWorst = gpuSum = gpuWorst = 0.0;
			Array.Clear(markerSum, 0, markerSum.Length);
			Array.Clear(counterSum, 0, counterSum.Length);
		}

		// frame_ms = the recent average, worst_ms = this frame.
		private void WriteSlow(double now, double frame, GameState game, string phase)
		{
			Cell("slow");
			Cell(now - openTime, 2);
			Match(game, phaseBefore, phase);
			Cell(1);
			Cell(1000.0 / frame, 1);
			Cell(average, 2);
			Cell(frame, 2);
			Empty(7);
			Cell(counterLast[GARBAGE] / 1024.0, 2);
			Cell(counterLast[GARBAGE] / 1024.0, 2);
			for (int i = GARBAGE + 1; i < counterLast.Length; i++)
			{
				Cell(counterLast[i]);
			}
			Machine();
			Cell(previousLog, 3);
			Cell(previousLog, 3);
			long sum = 0L;
			bool found = false;
			for (int i = 0; i < Markers.Length; i++)
			{
				sum += markerFound[i] ? markerLast[i] : 0L;
				found |= markerFound[i];
				if (i == Markers.Length - 1 || Markers[i + 1].column != Markers[i].column)
				{
					MarkerCell(found, sum);
					sum = 0L;
					found = false;
				}
			}
			EndRow();
		}

		// scene, turn, phase ("Build>Combat": the frame that changed it), state, players, islands, time_scale
		private void Match(GameState game, string before, string phase)
		{
			Cell(scene);
			if ((object)game == null)
			{
				Empty(5);
			}
			else
			{
				Cell(game.TurnCounter);
				if (before != null && !ReferenceEquals(before, phase))
				{
					Text(before);
					buffer[used++] = (byte)'>';
				}
				Cell(phase);
				Cell(StateName(game));
				Cell(game.Players.Count);
				Cell(game.islands.Count);
			}
			Cell(Time.timeScale, 2);
		}

		private void Machine()
		{
			for (int i = 0; i < memory.Length; i++)
			{
				Cell(memory[i].Valid ? memory[i].LastValue / (1024 * 1024) : 0L);
			}
			Cell(Screen.width);
			Cell(Screen.height);
			Cell(QualitySettings.vSyncCount);
			Cell(Application.targetFrameRate);
			Cell(Application.isFocused ? 1 : 0);
		}

		// Nanoseconds as milliseconds.
		private void MarkerCell(bool found, double nanoseconds)
		{
			if (found)
			{
				Cell(nanoseconds / 1000000.0, 3);
			}
			else
			{
				Empty(1);
			}
		}

		// ---------------------------------------------------------------- writing without garbage

		private void Empty(int count)
		{
			for (int i = 0; i < count; i++)
			{
				buffer[used++] = (byte)',';
			}
		}

		private void Cell(string text)
		{
			Text(text);
			buffer[used++] = (byte)',';
		}

		private void Text(string text)
		{
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				buffer[used++] = c == ',' || c < ' ' || c > '~' ? (byte)'_' : (byte)c;
			}
		}

		private void Cell(long value)
		{
			Digits(value, 1);
			buffer[used++] = (byte)',';
		}

		private void Cell(double value, int decimals)
		{
			long scale = decimals == 1 ? 10L : decimals == 2 ? 100L : 1000L;
			long scaled = (long)Math.Round(value * scale);
			if (scaled < 0L)
			{
				buffer[used++] = (byte)'-';
				scaled = -scaled;
			}
			Digits(scaled / scale, 1);
			buffer[used++] = (byte)'.';
			Digits(scaled % scale, decimals);
			buffer[used++] = (byte)',';
		}

		private void Digits(long value, int minimum)
		{
			if (value < 0L)
			{
				buffer[used++] = (byte)'-';
				value = -value;
			}
			int length = 1;
			for (long rest = value / 10L; rest > 0L; rest /= 10L)
			{
				length++;
			}
			length = Math.Max(length, minimum);
			for (int i = length - 1; i >= 0; i--)
			{
				buffer[used + i] = (byte)('0' + value % 10L);
				value /= 10L;
			}
			used += length;
		}

		private void EndRow()
		{
			buffer[used - 1] = (byte)'\n';
		}

		// Header lines only (makes garbage).
		private void Line(string text)
		{
			if (used + text.Length + 1 > buffer.Length)
			{
				Flush();
			}
			for (int i = 0; i < text.Length; i++)
			{
				buffer[used++] = text[i] <= '~' ? (byte)text[i] : (byte)'?';
			}
			buffer[used++] = (byte)'\n';
		}

		private void Flush()
		{
			try
			{
				stream.Write(buffer, 0, used);
				stream.Flush();
			}
			catch (Exception e)
			{
				Debug.LogWarning("[SpeedLog] stopped: " + e.Message);
				stream.Dispose();
				stream = null;
			}
			used = 0;
		}
	}
}
#endif
