using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// Building button of the build bar: icon button plus padlocks for demo-locked and not yet researched buildings.
	public class BuildingButton : MonoBehaviour
	{
		[SerializeField]
		[Header("Reference")]
		private ButtonIcon button;

		[FormerlySerializedAs("padLock")]
		[SerializeField]
		private Image padLockDemo;

		[SerializeField]
		private Image padLockResearch;

		public ButtonIcon Button => button;

		public bool DemoLocked
		{
			set => padLockDemo.gameObject.SetActive(value);
		}

		public bool ResearchLocked
		{
			set => padLockResearch.gameObject.SetActive(value);
		}
	}
}
