using UnityEngine;

namespace DiceKingdoms.Meta
{
	[CreateAssetMenu(fileName = "LocalVersion", menuName = "Dice-Kingdoms/LocalVersion", order = 3)]
	public class LocalVersion : ScriptableObject
	{
		[SerializeField]
		private Version version;

		public Version Version => version;

		protected void OnEnable()
		{
			Debug.Log("Version " + version.Render);
		}
	}
}
