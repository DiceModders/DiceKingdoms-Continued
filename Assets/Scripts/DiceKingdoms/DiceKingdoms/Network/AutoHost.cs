using MLAPI;
using UnityEngine;

namespace DiceKingdoms.Network
{
	// Starts hosting as soon as the scene starts (used by test/dev scenes).
	public class AutoHost : MonoBehaviour
	{
		protected void Start()
		{
			FindAnyObjectByType<NetworkingManager>().StartHost();
		}
	}
}
