using System;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// The graphics card needs a prepared "pipeline" for every combination of shader and drawing settings; the first use of one can hold up a frame.
    /// A development build records the ones a session uses and saves the list on quit to <see cref="RecordedFile"/> (a later session adds to it).
    /// With that file as Assets/Resources/Pipelines.graphicsstate a release prepares them on worker threads while it starts.
    /// Only a preparation: without the file, or with another graphics API, everything works as before.
    /// </summary>
    public static class PipelineStates
    {
        public const string RESOURCE = "Pipelines";

        // Kept while the game runs: the worker threads read it.
        private static GraphicsStateCollection states;

        public static string RecordedFile => Path.Combine(Application.persistentDataPath, RESOURCE + ".graphicsstate");

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            try
            {
#if DEVELOPMENT_BUILD
                if (Record(RecordedFile)) Application.quitting += () => Save(RecordedFile);
#else
                WarmUp();
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("Pipeline list: " + e.Message);
            }
        }
#endif

        /// <summary>Starts recording, on top of what an earlier session of the same platform and graphics API saved.</summary>
        public static bool Record(string file)
        {
            states = File.Exists(file) ? new GraphicsStateCollection(file) : new GraphicsStateCollection();
            if (states.totalGraphicsStateCount > 0 && Fits(states) && states.BeginTrace()) return true;
            states = new GraphicsStateCollection();
            return states.BeginTrace();
        }

        /// <summary>Ends the recording and writes the list; returns the number of recorded pipelines.</summary>
        public static int Save(string file)
        {
            if (states == null || !states.isTracing) return 0;
            states.EndTrace();
            return states.SaveToFile(file) ? states.totalGraphicsStateCount : 0;
        }

        /// <summary>Starts preparing the listed pipelines in the background; false when there is no list for this computer.</summary>
        public static bool WarmUp()
        {
            states = Resources.Load<GraphicsStateCollection>(RESOURCE);
            if (states == null || !Fits(states)) return false;
            states.WarmUp();
            return true;
        }

        private static bool Fits(GraphicsStateCollection list)
        {
            return list.graphicsDeviceType == SystemInfo.graphicsDeviceType && list.runtimePlatform == Application.platform;
        }
    }
}
