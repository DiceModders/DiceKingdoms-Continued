using DiceKingdoms.Interface;
using UnityEngine;
using Utility.Steamworks;

namespace DiceKingdoms.Meta
{
	/// <summary>Version corner label ("v1.0.4", prefixed with "Demonstration version" in the demo).</summary>
	public class VersionLabel : MonoBehaviour
	{
		[SerializeField]
		private Label label;

		[SerializeField]
		private LocalVersion localVersion;

		protected void Start()
		{
			StructuredText text = StructuredText.EMPTY;
			if (SteamworksInit.IsSteamAndDemo)
				text += $"<color=#feae34>Demonstration version</color>     ";
			text += $"{localVersion.Version.Render}";
			label.SetText(text);
		}
	}
}
