using UnityEngine;

namespace DiceKingdoms.Environment
{
	public class EnableForQuality : MonoBehaviour
	{
		[SerializeField]
		private Behaviour[] behaviours;

		[SerializeField]
		private int requiredQualityLevel;

		private int previousQualityLevel;

		protected void Start()
		{
		}

		protected void Update()
		{
		}
	}
}
