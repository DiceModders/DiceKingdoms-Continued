using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using Steamworks;
using UnityEngine;
using UnityEngine.Networking;
using Utility.Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Every 30 s (first after 1 s) compares the running Steam build with the branch's latest build id from
	/// api.steamcmd.net and shows <see cref="display"/> while they differ.
	/// </summary>
	public class CheckForUpdates : MonoBehaviour
	{
		[Serializable]
		private struct Response
		{
			[Serializable]
			public struct Data
			{
				[Serializable]
				public struct Depots
				{
					[Serializable]
					public struct Branch
					{
						public string buildid;
					}

					public Dictionary<string, Branch> branches;
				}

				public Depots depots;
			}

			public Dictionary<string, Data> data;

			public string status;
		}

		private const float FIRST_CHECK_DELAY = 1f;

		private const string DEFAULT_BRANCH = "public";

		[Header("References")]
		[SerializeField]
		private GameObject display;

		private const float CHECK_PERIOD = 30f;

		public bool UpdateAvailable { get; private set; }

		protected void OnEnable()
		{
			StartCoroutine(Check());
		}

		protected void OnDisable()
		{
			StopAllCoroutines();
		}

		private IEnumerator Check()
		{
			yield return new WaitForSecondsRealtime(FIRST_CHECK_DELAY);
			WaitForSecondsRealtime period = new WaitForSecondsRealtime(CHECK_PERIOD);
			while (isActiveAndEnabled)
			{
				SteamworksInit steam = SteamworksInit.Instance;
				if (steam == null || !SteamClient.IsValid)
					yield break;
				string appId = steam.AppId.ToString();
				using (UnityWebRequest request = UnityWebRequest.Get(string.Format("https://api.steamcmd.net/v1/info/{0}", steam.AppId)))
				{
					yield return request.SendWebRequest();
					if (request.result == UnityWebRequest.Result.Success)
					{
						Response response = JsonConvert.DeserializeObject<Response>(request.downloadHandler.text);
						string branch = SteamApps.CurrentBetaName ?? DEFAULT_BRANCH;
						string latest = response.data[appId].depots.branches[branch].buildid;
						bool available = latest != SteamApps.BuildId.ToString();
						if (available != UpdateAvailable)
						{
							UpdateAvailable = available;
							display.SetActive(available);
							Debug.Log(string.Format("Update available: {0}.", available));
						}
					}
					else
					{
						Debug.LogWarning("Failed checking for updates: " + request.error);
					}
				}
				yield return period;
			}
		}
	}
}
