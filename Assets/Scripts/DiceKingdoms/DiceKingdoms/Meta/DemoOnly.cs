using Utility.Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Hides its object unless the game runs as the Steam demo. Checked every frame
	/// because animations switch children on again (Victory.anim turns "Meta Buttons/Demo Only/Steam" on).
	/// </summary>
	public class DemoOnly : MonoBehaviour
	{
		protected void Update()
		{
			if (!SteamworksInit.IsSteamAndDemo)
			{
				gameObject.SetActive(false);
			}
		}
	}
}