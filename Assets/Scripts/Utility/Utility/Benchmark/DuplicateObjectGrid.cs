using UnityEngine;

namespace Utility.Benchmark
{
	public class DuplicateObjectGrid : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Transform objectToDuplicate;

		[SerializeField]
		[Header("Constants")]
		private int gridWidth;

		[SerializeField]
		private float gridUnitLength;

		public void Clear()
		{
		}

		public void Duplicate()
		{
		}
	}
}
