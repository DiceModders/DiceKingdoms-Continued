using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Steamworks;
using UnityEngine;

namespace Utility.Steamworks
{
    /// <summary>
    /// Starts Steam for the game and keeps its callbacks running (one instance, survives scene loads).
    /// Same public API and serialized fields as the original (MainMenu scene: mainAppId 1501690,
    /// demoAppId 2136540, appIdFilePath "GameMeta/steam-app-id.txt").
    /// Differences: when Steam is not available it says so and closes, avatars are
    /// converted with one raw texture upload (the original used SetPixel per pixel and lost one row), and
    /// <see cref="AvatarLoaded"/> lets UI react to new avatars instead of asking every frame.
    /// </summary>
    public class SteamworksInit : MonoBehaviour
    {
        public enum AvatarSize
        {
            SMALL = 0,
            MEDIUM = 1,
            LARGE = 2
        }

        struct AvatarResult
        {
            public bool Ready;
            public Sprite Sprite;
        }

        const float AvatarPixelsPerUnit = 100f;

        // Steam downloads the pictures of friends on its own time and until then answers "no picture": asked again after these waits (ms).
        static readonly int[] AvatarWaits = { 500, 1000, 2000, 4000, 8000, 16000 };

        [SerializeField]
        [Header("References")]
        uint mainAppId = 1501690;

        [SerializeField]
        uint demoAppId = 2136540;

        [SerializeField]
        string appIdFilePath = "GameMeta/steam-app-id.txt";

        readonly Dictionary<(ulong friend, AvatarSize size), AvatarResult> avatars = new Dictionary<(ulong, AvatarSize), AvatarResult>();

        /// <summary>Raised on the main thread when an avatar finished loading (sprite may be null: no avatar).</summary>
        public static event Action<SteamId, AvatarSize, Sprite> AvatarLoaded;

        /// <summary>Raised after Steam was started successfully (also after a switch to the demo app).</summary>
        public static event Action Started;

        public uint AppId { get; private set; }

        public bool IsDemo => AppId != mainAppId;

        public static SteamworksInit Instance { get; private set; }

        /// <summary>Steam is running the demo build.</summary>
        public static bool IsSteamAndDemo => Instance != null && Instance.AppId != Instance.mainAppId;

        /// <summary>Steam is running and the player owns the demo.</summary>
        public static bool IsSteamAndOwnsDemo => Instance != null && SteamClient.IsValid && Instance.OwnsDemo;

        bool OwnsDemo => SteamApps.IsSubscribedToApp(demoAppId);

        protected void Awake()
        {
            if (Instance != null)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(this);

            AppId = ReadAppId();
            if (AppId != mainAppId && AppId != demoAppId)
                throw new ArgumentException($"Unknown Steam app id {AppId}");

#if !UNITY_EDITOR
            if (SteamClient.RestartAppIfNecessary(AppId))
            {
                Application.Quit();
                return;
            }
#endif
            if (!StartSteam(AppId)) TellAndQuit();
        }

        /// <summary>No button of the menu works without Steam: say what is missing and close.</summary>
        static void TellAndQuit()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            const uint warningIcon = 0x30, inFront = 0x10000 | 0x40000; // MB_ICONWARNING, MB_SETFOREGROUND | MB_TOPMOST
            MessageBoxW(IntPtr.Zero, "The game could not connect to Steam.\n\n" +
                "Steam must be running, and the original Dice Kingdoms must be in the library of your Steam account.\n\n" +
                "Start Steam, then open the game again.", Application.productName, warningIcon | inFront);
            Application.Quit();
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
#endif

        uint ReadAppId()
        {
            try
            {
                if (File.Exists(appIdFilePath) && uint.TryParse(File.ReadAllText(appIdFilePath).Trim(), out var id)) return id;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Steam] could not read {appIdFilePath}: {e.Message}");
            }
            return mainAppId;
        }

        bool StartSteam(uint appId)
        {
            try
            {
                SteamClient.Init(appId, asyncCallbacks: false);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                Debug.Log($"[Steam] started for app {appId} as {SteamClient.Name} ({SteamClient.SteamId})");
#endif
                // Built-in mods (Fixes clock): told once Steam runs.
                Action started = Started;
                if (started != null)
                {
                    try { started(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                return true;
            }
            catch (Exception e)
            {
                // Steam not running, not signed in, or the game is not in the account's library.
                Debug.LogError($"[Steam] could not start: {e.Message}");
                return false;
            }
        }

        protected void Update()
        {
            if (SteamClient.IsValid) SteamClient.RunCallbacks();
        }

        protected void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            foreach (var result in avatars.Values)
                if (result.Sprite != null) Destroy(result.Sprite.texture);
            avatars.Clear();
            if (SteamClient.IsValid) SteamClient.Shutdown();
        }

        public void SwitchToDemo()
        {
            if (SteamClient.IsValid) SteamClient.Shutdown();
            AppId = demoAppId;
            StartSteam(AppId);
        }

        // ------------------------------------------------------------------ avatars

        /// <summary>
        /// Avatar of a Steam user. Returns false while it is still loading (loading starts on the first call)
        /// or when the user has no avatar; subscribe to <see cref="AvatarLoaded"/> to be told when it arrives.
        /// </summary>
        public static bool GetAvatar(SteamId friendId, AvatarSize size, out Sprite sprite)
        {
            if (Instance == null) { sprite = null; return false; }
            return Instance.DoGetAvatar(friendId, size, out sprite);
        }

        bool DoGetAvatar(SteamId friendId, AvatarSize size, out Sprite sprite)
        {
            var key = (friendId.Value, size);
            if (!avatars.TryGetValue(key, out var result))
            {
                avatars[key] = default; // loading
                if (SteamClient.IsValid) _ = Retrieve(friendId, size);
                result = avatars[key]; // already there when Steam held the picture: Retrieve then ends at once
            }
            sprite = result.Sprite;
            return result.Ready && sprite != null;
        }

        async Task Retrieve(SteamId friendId, AvatarSize size)
        {
            var friend = new Friend(friendId);
            global::Steamworks.Data.Image? image = null;
            int waits = 0;
            try
            {
                while (true)
                {
                    image = size switch
                    {
                        AvatarSize.SMALL => await friend.GetSmallAvatarAsync(),
                        AvatarSize.MEDIUM => await friend.GetMediumAvatarAsync(),
                        AvatarSize.LARGE => await friend.GetLargeAvatarAsync(),
                        _ => throw new ArgumentOutOfRangeException(nameof(size), size, null)
                    };
                    if (image.HasValue || waits == AvatarWaits.Length) break;
                    await Task.Delay(AvatarWaits[waits++]);
                    if (this == null || !SteamClient.IsValid) return; // destroyed or Steam closed while waiting
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Steam] avatar of {friendId} failed: {e.Message}");
            }
            if (this == null) return; // destroyed while waiting
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (waits > 0) Debug.Log($"[Steam] avatar of {friend.Name}: {(image.HasValue ? "arrived" : "none")} after {waits} more tries");
#endif

            var sprite = image.HasValue ? ToSprite(image.Value) : null;
            avatars[(friendId.Value, size)] = new AvatarResult { Ready = true, Sprite = sprite };
            AvatarLoaded?.Invoke(friendId, size, sprite);
        }

        static Sprite ToSprite(global::Steamworks.Data.Image image)
        {
            int width = (int)image.Width, height = (int)image.Height;
            if (width == 0 || height == 0 || image.Data == null) return null;

            // Steam rows go top to bottom, Unity textures bottom to top: flip while copying.
            int stride = width * 4;
            var flipped = new byte[image.Data.Length];
            for (int y = 0; y < height; y++)
                Buffer.BlockCopy(image.Data, y * stride, flipped, (height - 1 - y) * stride, stride);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Trilinear, name = "Steam Avatar" };
            texture.LoadRawTextureData(flipped);
            texture.Apply(false, true); // upload, drop the CPU copy
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), AvatarPixelsPerUnit);
        }
    }
}
