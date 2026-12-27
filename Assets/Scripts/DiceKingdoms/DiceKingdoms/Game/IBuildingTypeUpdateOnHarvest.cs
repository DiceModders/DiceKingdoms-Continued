namespace DiceKingdoms.Game
{
	public interface IBuildingTypeUpdateOnHarvest
	{
		void ApplyHarvest(Island island, Building building);
	}
}
