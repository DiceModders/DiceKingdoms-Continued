using UnityEngine;

namespace DiceKingdoms.Game
{
	public class PoolingBuffering : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private BuildingTypes buildingTypes;

		[SerializeField]
		private ParticleSystem[] particleEffectsPrefabs;

		[SerializeField]
		private CombatGrid combatGridPrefab;

		private GameState gameState;

		protected void Awake()
		{
		}
	}
}
