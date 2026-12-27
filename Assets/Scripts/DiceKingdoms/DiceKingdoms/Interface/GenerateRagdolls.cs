using System;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	[CreateAssetMenu(fileName = "GenerateRagdolls", menuName = "Dice-Kingdoms/GenerateRagdolls", order = 0)]
	public class GenerateRagdolls : ScriptableObject
	{
		[Serializable]
		public struct Definition
		{
			public Transform modelPrefab;

			public ReplaceWithRagdoll[] linkTo;
		}

		[Header("References")]
		[SerializeField]
		private Ragdoll baseRagdollPrefab;

		[SerializeField]
		private string ragdollPrefabsFolder;

		[Header("Constants")]
		[SerializeField]
		private float angularDrag;

		[SerializeField]
		private float massFactor;

		[SerializeField]
		private RigidbodyInterpolation interpolation;
	}
}
