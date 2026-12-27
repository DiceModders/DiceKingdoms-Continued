using System.Collections.Generic;
using DiceKingdoms.Network;

namespace DiceKingdoms.Game
{
	// One disaster hitting Target (sent by Source). Seed comes from GameState.random on the host; every machine plays
	// the disaster with new Unity.Mathematics.Random(Seed), so all draws are identical everywhere.
	public class DisasterOccurrence
	{
		private NetRef<Player> SourceRef { get; }

		private NetRef<Player> TargetRef { get; }

		public Disaster Disaster { get; }

		public Player Source => SourceRef;

		public Player Target => TargetRef;

		public uint Seed { get; }

		// Source and target must be non-null (the original dereferences both).
		public DisasterOccurrence(Disaster disaster, Player source, Player target, uint seed)
		{
			Disaster = disaster;
			SourceRef = source.Ref;
			TargetRef = target.Ref;
			Seed = seed;
		}

		// Same as the Random(uint) constructor: state = seed, then one xorshift step.
		public IEnumerable<int> Execute(GameState gameState)
		{
			uint state = Seed;
			state ^= state << 13;
			state ^= state >> 17;
			state ^= state << 5;
			Unity.Mathematics.Random random = default;
			random.state = state;
			return Disaster.Execute(gameState, this, random);
		}
	}
}
