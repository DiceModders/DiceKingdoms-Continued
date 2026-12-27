using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Extra panel of the building information for one building type (market, university).
	[RequireComponent(typeof(RectTransform))]
	public class SpecializedPanel : MonoBehaviour
	{
		private RectTransform rectTransform;

		private BuildingSelector.BuildingOnIsland? selection;

		public RectTransform RectTransform => rectTransform != null ? rectTransform : rectTransform = GetComponent<RectTransform>();

		// Every assignment notifies the subclass (the original did not compare).
		public BuildingSelector.BuildingOnIsland? Selection
		{
			get => selection;
			set
			{
				selection = value;
				OnSelectionChanged();
			}
		}

		protected void Awake()
		{
			rectTransform = GetComponent<RectTransform>();
		}

		protected virtual void OnSelectionChanged()
		{
		}
	}
}
