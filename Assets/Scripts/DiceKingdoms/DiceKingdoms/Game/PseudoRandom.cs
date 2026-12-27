using Unity.Mathematics;
using UnityEngine.Assertions;
using Utility.SoftFloat;

namespace DiceKingdoms.Game
{
	// Pseudo-random distribution (lock-step): the chance rises after each failure and drops after each success, always pulled
	// back toward the base probability. All math in soft float so every machine gets the same bits.
	public struct PseudoRandom
	{
		public sfloat probability;

		private readonly bool init;

		private sfloat nextProbability;

		// Steepness of Decrease (5).
		private static readonly sfloat factor = (sfloat)5;

		// Blend toward the new value (0.9f, raw 0x3F666666).
		private static readonly sfloat adjusted = sfloat.FromRaw(0x3F666666u);

		public sfloat State => nextProbability;

		public PseudoRandom(sfloat probability)
		{
			this.probability = probability;
			init = true;
			nextProbability = probability;
		}

		// 1 - (1 - x) * exp(factor * (1 - x)^2 * x^2), operation order as the original.
		private static sfloat Decrease(sfloat x)
		{
			sfloat oneMinusX = sfloat.One - x;
			sfloat exponent = factor * mathsf.sq(sfloat.One - x) * mathsf.sq(x);
			return sfloat.One - oneMinusX * mathsf.exp(exponent);
		}

		private static sfloat Increase(sfloat x)
		{
			return sfloat.One - Decrease(sfloat.One - x);
		}

		// One xorshift step (Unity.Mathematics.Random.NextState): success when the top 24 bits of the old state are below
		// nextProbability * 2^24 (sfloat to int truncation).
		public bool Sample(ref Random rand)
		{
			Assert.IsTrue(init, "Initialized");
			uint old = rand.state;
			uint s = old ^ (old << 13);
			s ^= s >> 17;
			s ^= s << 5;
			rand.state = s;
			int threshold = (int)(nextProbability * (sfloat)0x1000000);
			bool success = (int)(old >> 8) < threshold;
			sfloat next = success ? Decrease(nextProbability) : Increase(nextProbability);
			sfloat blended = adjusted * next;
			sfloat baseline = (sfloat.One - adjusted) * probability;
			nextProbability = blended + baseline;
			return success;
		}

		// Expected chance of the i-th sample (debug only, recursive like the original).
		public sfloat P(int i)
		{
			if (i == 0)
			{
				return probability;
			}
			sfloat p = P(i - 1);
			sfloat a = p * Decrease(p);
			sfloat b = (sfloat.One - p) * Increase(p);
			return a + b;
		}
	}
}
