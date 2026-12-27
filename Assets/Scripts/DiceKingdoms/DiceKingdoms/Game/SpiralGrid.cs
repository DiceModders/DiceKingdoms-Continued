using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;

namespace DiceKingdoms.Game
{
	// Square spiral from a centre: the centre, then runs of 1,1,2,2,3,3... tiles turning EAST, NORTH, WEST, SOUTH.
	// The last run length (size - 1) is walked three times, so the walk covers a size x size square.
	// Iteration order is lock-step (start-phase auto placement, AI placement).
	public static class SpiralGrid
	{
		public readonly struct Enumerable
		{
			public struct Enumerator : IEnumerator<int2>, IEnumerator, IDisposable
			{
				private bool first;

				private int2 position;

				private int step;

				private int stepTurnIndex;

				private GridTransform.Orientation turnOrientation;

				private int turnProgress;

				private readonly int2 center;

				private readonly int size;

				public int2 Current => position;

				object IEnumerator.Current => position;

				public Enumerator(int2 center, int size)
				{
					first = false;
					position = default;
					step = 0;
					stepTurnIndex = 0;
					turnOrientation = default;
					turnProgress = 0;
					this.center = center;
					this.size = size;
					Reset();
				}

				public bool MoveNext()
				{
					if (first)
					{
						first = false;
						return true;
					}
					if (step >= size)
					{
						return false;
					}
					position += turnOrientation.Direction;
					turnProgress++;
					if (turnProgress >= step)
					{
						turnProgress = 0;
						turnOrientation = turnOrientation.Increment;
						stepTurnIndex++;
						if (stepTurnIndex >= (step == size - 1 ? 3 : 2))
						{
							step++;
							stepTurnIndex = 0;
						}
					}
					return true;
				}

				public void Reset()
				{
					position = center;
					first = true;
					step = 1;
					stepTurnIndex = 0;
					turnOrientation = GridTransform.Orientation.EAST;
					turnProgress = 0;
				}

				public void Dispose()
				{
				}
			}

			private readonly int2 center;

			private readonly int size;

			public Enumerable(int2 center, int size)
			{
				this.center = center;
				this.size = size;
			}

			public Enumerator GetEnumerator()
			{
				return new Enumerator(center, size);
			}
		}

		public static Enumerable Enumerate(int2 center, int size)
		{
			return new Enumerable(center, size);
		}
	}
}
