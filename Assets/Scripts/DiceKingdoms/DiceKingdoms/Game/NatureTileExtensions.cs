using System.Runtime.CompilerServices;

namespace DiceKingdoms.Game
{
	public static class NatureTileExtensions
	{
		// Everything but FLOWER blocks building (flowers are removed by the building).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool BlocksBuilding(this NatureTile natureTile) => natureTile != NatureTile.FLOWER;

		// FISH lives on WATER, everything else on GRASS.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool ValidOn(this NatureTile natureTile, GroundTile groundTile) => natureTile == NatureTile.FISH ? groundTile == GroundTile.WATER : groundTile == GroundTile.GRASS;

		// TREE, ROCK, SCORCHED_EARTH, LAVA.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool Cleanable(this NatureTile natureTile) => (uint)natureTile <= (uint)NatureTile.LAVA;
	}
}
