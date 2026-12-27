using UnityEngine;

namespace Utility.Models
{
	[CreateAssetMenu(fileName = "ImportFromBlender", menuName = "Utility/ImportFromBlender", order = 128)]
	public class ImportFromBlender : ScriptableObject
	{
		[SerializeField]
		private string blenderExecutable;

		[SerializeField]
		private string sourceModelsFolder;

		[SerializeField]
		private string destinationModelsFolder;

		[SerializeField]
		private string subPath;

		[SerializeField]
		private bool forceAll;
	}
}
