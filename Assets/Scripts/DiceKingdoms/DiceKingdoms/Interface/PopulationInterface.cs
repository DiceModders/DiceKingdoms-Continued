using System;
using System.Collections;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// HUD population counter = housing buildings of the local island.
	// Rebuild: refreshed on IslandGrid.onBuildingsChanged instead of counting the buildings every frame.
	public class PopulationInterface : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Counter counterPopulation;

		private Interface @interface;

		private IslandGrid boundGrid;

		private Action onBuildingsChanged;

		public int Population
		{
			set
			{
				if (counterPopulation.TargetValue != value)
				{
					counterPopulation.TargetValue = value;
				}
			}
		}

		protected void Awake()
		{
			@interface = GetComponentInParent<Interface>();
			onBuildingsChanged = Refresh;
		}

		protected void OnEnable()
		{
			if (!TryBind())
			{
				StartCoroutine(BindWhenIslandKnown());
			}
		}

		protected void OnDisable()
		{
			if (boundGrid != null)
			{
				boundGrid.onBuildingsChanged -= onBuildingsChanged;
				boundGrid = null;
			}
		}

		private IEnumerator BindWhenIslandKnown()
		{
			while (!TryBind())
			{
				yield return null;
			}
		}

		private bool TryBind()
		{
			Island island = @interface != null ? @interface.Island : null;
			if (island == null)
			{
				return false;
			}
			boundGrid = island.grid;
			boundGrid.onBuildingsChanged += onBuildingsChanged;
			Refresh();
			return true;
		}

		private void Refresh()
		{
			if (boundGrid != null)
			{
				Population = boundGrid.Population;
			}
		}
	}
}
