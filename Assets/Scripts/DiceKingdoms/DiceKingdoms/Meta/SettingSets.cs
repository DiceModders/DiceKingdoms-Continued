using System.IO;
using Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Owns the four setting sets (one instance, survives scene loads). Each set is "{localFolder}/{name}.json";
	/// remote sets go to Steam Cloud (remote storage) when Steam runs, else to the local file.
	/// </summary>
	public class SettingSets : MonoBehaviour
	{
		private const string EXTENSION = ".json";

		[Header("Meta")]
		[SerializeField]
		private string localFolder;

		[Header("Setting Sets")]
		public VideoSettings videoSettings;

		public AudioSettings audioSettings;

		public InputSettings inputSettings;

		public GameSettings gameSettings;

		// Rebuild: the built-in mods' switches, made in code and kept in a local file (GameSettings/mods.json),
		// never in Steam Cloud, whose files the original game shares.
		[System.NonSerialized]
		public DiceKingdoms.Mods.ModSettings modSettings; // made in Awake (not in a field initializer: those can run off the main thread)

		private SettingSet[] settingSets;

		public static SettingSets Instance { get; private set; }

		protected void Awake()
		{
			if (Instance != null)
			{
				Destroy(gameObject);
				return;
			}
			Instance = this;
			modSettings ??= new DiceKingdoms.Mods.ModSettings();
			settingSets = new SettingSet[] { videoSettings, audioSettings, inputSettings, gameSettings, modSettings };
			Load();
			DontDestroyOnLoad(gameObject);
		}

		protected void OnDestroy()
		{
			if (Instance == this)
				Instance = null;
		}

		private string Path(SettingSet settingSet) => System.IO.Path.Combine(localFolder, settingSet.name + EXTENSION);

		/// <summary>Writes a file to Steam Cloud (remote) or to disk (creating its folder).</summary>
		public static void Store(bool remote, string path, byte[] bytes)
		{
			// Offline start (rebuild only): Steam Cloud unavailable, keep the file locally.
			if (remote && SteamClient.IsValid)
			{
				SteamRemoteStorage.FileWrite(path, bytes);
				return;
			}
			Directory.GetParent(path)?.Create();
			File.WriteAllBytes(path, bytes);
		}

		/// <summary>Reads a file from Steam Cloud (remote) or disk; false (bytes null) when it does not exist.</summary>
		public static bool Get(bool remote, string path, out byte[] bytes)
		{
			if (remote && SteamClient.IsValid)
			{
				if (SteamRemoteStorage.FileExists(path))
				{
					bytes = SteamRemoteStorage.FileRead(path);
					return true;
				}
			}
			else if (File.Exists(path))
			{
				bytes = File.ReadAllBytes(path);
				return true;
			}
			bytes = null;
			return false;
		}

		[ContextMenu("Save")]
		public void Save()
		{
			for (int i = 0; i < settingSets.Length; i++)
			{
				SettingSet settingSet = settingSets[i];
				Store(settingSet.remote && SteamClient.IsValid, Path(settingSet), settingSet.Export());
			}
		}

		[ContextMenu("Load")]
		private void Load()
		{
			for (int i = 0; i < settingSets.Length; i++)
			{
				SettingSet settingSet = settingSets[i];
				if (Get(settingSet.remote && SteamClient.IsValid, Path(settingSet), out byte[] bytes) && bytes != null)
					settingSet.InitImport(bytes);
				else
					settingSet.InitDefault();
			}
		}
	}
}
