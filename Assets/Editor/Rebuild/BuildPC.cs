using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DKRebuild.Editor
{
    // Windows x64 builds. In the editor: menu "Dice Kingdoms". Batch mode:
    //   Unity.exe -batchmode -quit -projectPath <project> -executeMethod DKRebuild.Editor.BuildPC.Release      (or BuildPC.Dev)
    // Release: IL2CPP, not a development build. Dev: development build, Mono (script debugging off).
    // Output: <builds>/release or <builds>/dev. <builds> = -buildRoot <folder>, else a folder "builds" beside the project, else "Builds" in it.
    // Report: Logs/build-report-release.txt or Logs/build-report.txt.
    public static class BuildPC
    {
        // Decide the settings folder (AppData\LocalLow\<company>\<product>) and the registry key. Not the original's company, so the two
        // never share settings, saves or logs.
        public const string COMPANY = "DiceModders";
        public const string PRODUCT = "Dice-Kingdoms";
        private const string ORIGINAL_COMPANY = "Fivemid";

        private const string STEAM_APP_ID = "1501690";

        // Same build order as the original (level0 = MainMenu, level1 = SteamMultiplayer).
        private static readonly string[] SCENES = { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/SteamMultiplayer.unity" };

        // Made by a build next to the game, not meant for players (needed to read crash reports).
        private static readonly string[] NOT_FOR_PLAYERS = { "*_DoNotShip", "*_ButDontShipItWithYourGame" };

        [MenuItem("Dice Kingdoms/Build release")]
        public static void Release() => Build(false);

        [MenuItem("Dice Kingdoms/Build development")]
        public static void Dev() => Build(true);

        // Valve's library is not in the public repository (see README.md).
        private const string STEAM_LIBRARY = "Assets/Plugins/x86_64/steam_api64.dll";

        private static void Build(bool development)
        {
            if (!File.Exists(STEAM_LIBRARY))
                throw new BuildFailedException($"{STEAM_LIBRARY} is missing. Copy it from the finished game, see README.md.");
            string root = Path.Combine(BuildRoot(), development ? "dev" : "release");
            Directory.CreateDirectory(root);
            EditorBuildSettings.scenes = SCENES.Select(s => new EditorBuildSettingsScene(s, true)).ToArray();
            PlayerSettings.companyName = COMPANY;
            PlayerSettings.productName = PRODUCT;
            if (string.Equals(PlayerSettings.companyName, ORIGINAL_COMPANY, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("The company name of the original game would mix the two games' settings.");
            ApplyIcon();

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            ScriptingImplementation oldBackend = PlayerSettings.GetScriptingBackend(target);
            ManagedStrippingLevel oldStripping = PlayerSettings.GetManagedStrippingLevel(target);
            Il2CppCompilerConfiguration oldCompiler = PlayerSettings.GetIl2CppCompilerConfiguration(target);
            BuildReport report;
            try
            {
                PlayerSettings.SetScriptingBackend(target, development ? ScriptingImplementation.Mono2x : ScriptingImplementation.IL2CPP);
                if (!development)
                {
                    // The least stripping IL2CPP has: only unused parts of .NET and Unity go. Assets/link.xml names what is found by name.
                    PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Minimal);
                    PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
                }
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = SCENES,
                    locationPathName = Path.Combine(root, PRODUCT + ".exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                });
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, oldBackend);
                PlayerSettings.SetManagedStrippingLevel(target, oldStripping);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, oldCompiler);
            }

            // Next to the exe: Steam takes a copy that it did not install itself for the game (else it would start the installed one).
            File.WriteAllText(Path.Combine(root, "steam_appid.txt"), STEAM_APP_ID);
            string moved = development ? "" : MoveAside(root);
            WriteReport(report, development, moved);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Build {report.summary.result}, {report.summary.totalErrors} errors; see Logs.");
        }

        private static string BuildRoot()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-buildRoot");
            if (i >= 0 && i + 1 < arguments.Length) return Path.GetFullPath(arguments[i + 1]);
            string beside = Path.GetFullPath(Path.Combine(Application.dataPath, "../../builds"));
            return Directory.Exists(beside) ? beside : Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds"));
        }

        // The release folder holds only what players get; the rest goes to "<release>-symbols" beside it (replaced by every build).
        private static string MoveAside(string root)
        {
            var moved = new StringBuilder();
            string aside = root + "-symbols";
            foreach (string pattern in NOT_FOR_PLAYERS)
            {
                foreach (string folder in Directory.GetDirectories(root, pattern))
                {
                    Directory.CreateDirectory(aside);
                    string to = Path.Combine(aside, Path.GetFileName(folder));
                    if (Directory.Exists(to)) Directory.Delete(to, true);
                    Directory.Move(folder, to);
                    moved.AppendLine("moved to " + to);
                }
            }
            return moved.ToString();
        }

        private static void WriteReport(BuildReport report, bool development, string moved)
        {
            var lines = new StringBuilder();
            lines.AppendLine($"result {report.summary.result}, errors {report.summary.totalErrors}, warnings {report.summary.totalWarnings}, size {report.summary.totalSize / (1024 * 1024)} MB, time {report.summary.totalTime}");
            lines.AppendLine("scenes: " + string.Join(", ", SCENES));
            lines.Append(moved);
            foreach (BuildStep step in report.steps)
                foreach (BuildStepMessage m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception)
                        lines.AppendLine($"[{step.name}] {m.content}");
            string logs = Path.Combine(Application.dataPath, "../Logs");
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, development ? "build-report.txt" : "build-report-release.txt"), lines.ToString());
        }

        // The original game's icon (256 px) for every size.
        private const string ICON_PATH = "Assets/Rebuild/Icon/app-icon.png";

        private static void ApplyIcon()
        {
            AssetDatabase.ImportAsset(ICON_PATH, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(ICON_PATH);
            if (importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled
                || !importer.alphaIsTransparency)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(ICON_PATH);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        }
    }
}
