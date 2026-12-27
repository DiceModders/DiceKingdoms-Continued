using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// University panel: opens the technology window for the selected university's island.
	public class UniversityInterface : SpecializedPanel
	{
		[Header("References")]
		[SerializeField]
		private ButtonIcon technologyInterfaceButton;

		[SerializeField]
		private TechnologyInterface technologyInterface;

		[SerializeField]
		private ConfirmModal confirmModal;

		private BuildData buildData;

		private Island Island => buildData.Island;

		private GameState GameState => buildData.GameState;

		public void Init(BuildInterface buildInterface)
		{
			buildData = buildInterface.Data;
			technologyInterfaceButton.onClick += OpenTechnologies;
		}

		private void OpenTechnologies()
		{
			BuildingSelector.BuildingOnIsland? selected = Selection;
			if (!selected.HasValue)
			{
				return;
			}
			technologyInterface.Island = selected.GetValueOrDefault().island;
			technologyInterface.Toggle();
		}
	}
}
