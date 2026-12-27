using DiceKingdoms.Game;
using JetBrains.Annotations;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Start phase screen: the placer always holds the next start building; the selector is shown when none is left.
	public class StartInterface : PhaseInterface<StartData, StartIslandState>
	{
		[Header("References")]
		[SerializeField]
		private BuildingPlacer buildingPlacer;

		[SerializeField]
		private BuildingSelector buildingSelector;

		// As in the original: only WinInterface returns false.
		public override bool AllowSkip => true;

		private void OnEnable()
		{
			buildingPlacer.gameObject.SetActive(true);
		}

		public override void Enter()
		{
			base.Enter();
			buildingSelector.gameObject.SetActive(false);
			buildingPlacer.SetCurrentBuildingType(Data.NextBuildingType);
		}

		public override void Sync()
		{
			buildingPlacer.SetCurrentBuildingType(null);
			buildingPlacer.gameObject.SetActive(false);
			buildingSelector.gameObject.SetActive(true);
		}

		// Catches list changes made outside OnPlace (rejoin state copy); one reference compare per frame.
		protected void Update()
		{
			if (Data == null || TurnPhase.State != PhaseState.ACTIVE)
			{
				return;
			}
			BuildingType next = Data.NextBuildingType;
			if (buildingPlacer.CurrentBuildingType == next)
			{
				return;
			}
			buildingPlacer.SetCurrentBuildingType(next);
			buildingSelector.gameObject.SetActive(next == null);
		}

		[UsedImplicitly]
		public void OnPlace(Building building)
		{
			Data.PlaceBuilding(building);
			BuildingType next = Data.NextBuildingType;
			buildingPlacer.SetCurrentBuildingType(next);
			buildingSelector.gameObject.SetActive(next == null);
		}
	}
}
