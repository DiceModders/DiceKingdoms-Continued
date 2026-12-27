using System.Runtime.CompilerServices;

namespace DiceKingdoms.Game
{
	public static class GroundTileExtension
	{
		// Anything but WATER and WATER_ROCK.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool IsLand(this GroundTile groundTile) => groundTile != GroundTile.WATER && groundTile != GroundTile.WATER_ROCK;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool IsWaterOrSand(this GroundTile groundTile) => groundTile == GroundTile.WATER || groundTile == GroundTile.WATER_ROCK || groundTile == GroundTile.SAND;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool IsWater(this GroundTile groundTile) => groundTile == GroundTile.WATER || groundTile == GroundTile.WATER_ROCK;

		// GRASS, SAND, METEORITE, PIER (INNER_CLIFF and water are not).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool IsPassable(this GroundTile groundTile) => ((uint)groundTile - 2u <= 3u && groundTile != GroundTile.INNER_CLIFF) || groundTile == GroundTile.PIER;

		// Only GRASS and PIER carry land buildings.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool BlocksBuilding(this GroundTile groundTile) => groundTile != GroundTile.GRASS && groundTile != GroundTile.PIER;

		// Only open WATER carries water parts of buildings (WATER_ROCK blocks).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool BlocksWaterBuilding(this GroundTile groundTile) => groundTile != GroundTile.WATER;
	}
}
