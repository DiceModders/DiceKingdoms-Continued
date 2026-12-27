using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace Utility
{
	// Draw order is part of the simulation: one NextState per sample / swap, exactly as the original.
	public static class RandomExtensions
	{
		public static T NextSample<T>(this ref Unity.Mathematics.Random random, T[] array)
		{
			return array[random.NextInt(array.Length)];
		}

		public static T NextSample<T>(this ref Unity.Mathematics.Random random, NativeArray<T> array) where T : struct
		{
			return array[random.NextInt(array.Length)];
		}

		public static T NextSample<T>(this ref Unity.Mathematics.Random random, UnsafeList<T> list) where T : unmanaged
		{
			return list[random.NextInt(list.Length)];
		}

		public static T NextSample<T>(this ref Unity.Mathematics.Random random, IReadOnlyList<T> list)
		{
			int count = list.Count;
			return list[random.NextInt(count)];
		}

		// Fisher-Yates from the end: i = n-1 .. 1, j = NextInt(i + 1).
		public static void Shuffle<T>(this ref Unity.Mathematics.Random random, T[] array)
		{
			for (int i = array.Length - 1; i > 0; i--)
			{
				int j = random.NextInt(i + 1);
				(array[i], array[j]) = (array[j], array[i]);
			}
		}

		public static void Shuffle<T>(this ref Unity.Mathematics.Random random, List<T> list)
		{
			for (int i = list.Count - 1; i > 0; i--)
			{
				int j = random.NextInt(i + 1);
				T atJ = list[j];
				list[j] = list[i];
				list[i] = atJ;
			}
		}

		public static void Shuffle<T>(this ref Unity.Mathematics.Random random, NativeArray<T> array) where T : struct
		{
			for (int i = array.Length - 1; i > 0; i--)
			{
				int j = random.NextInt(i + 1);
				T atJ = array[j];
				array[j] = array[i];
				array[i] = atJ;
			}
		}

		// Scores are evaluated twice (total, then walk), as in the original; total summed in double like Enumerable.Sum.
		public static T NextWeightedSample<T>(this ref Unity.Mathematics.Random random, IReadOnlyList<T> collection, Func<T, float> score)
		{
			int count = collection.Count;
			double total = 0;
			for (int i = 0; i < count; i++)
				total += score(collection[i]);
			float remaining = random.NextFloat() * (float)total;
			for (int i = 0; i < count; i++)
			{
				T item = collection[i];
				float weight = score(item);
				if (remaining <= weight)
					return item;
				remaining -= weight;
			}
			return collection[collection.Count - 1];
		}

		// Marsaglia polar method; returns only the first value of the pair. Float math.log / math.sqrt like the original
		// (its Burst code uses the float versions; managed they equal the former Mathf calls).
		public static float NextFloatNormal(this ref Unity.Mathematics.Random random)
		{
			float u;
			float s;
			do
			{
				u = random.NextFloat() * 2f - 1f;
				float v = random.NextFloat() * 2f - 1f;
				s = u * u + v * v;
			}
			while (s >= 1f || s == 0f);
			return u * math.sqrt(-2f * math.log(s) / s);
		}

		// Never 0 (a zero seed is invalid for Random).
		public static uint NextSeed(this ref Unity.Mathematics.Random random)
		{
			return random.NextUInt(1u, uint.MaxValue);
		}
	}
}
