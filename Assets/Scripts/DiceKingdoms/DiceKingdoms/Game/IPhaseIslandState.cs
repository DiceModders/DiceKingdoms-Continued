namespace DiceKingdoms.Game
{
	public interface IPhaseIslandState<in TSelf>
	{
		void CopyFrom(TSelf other);
	}
}
