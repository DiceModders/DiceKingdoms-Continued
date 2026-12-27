using System;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Utility.Collections
{
	// 1-based binary min-heap on int keys (Burst friendly). data[0] holds a Minimum sentinel so sift-up stops at the root.
	// Tie order is part of the combat pathfinding result (lock-step): sift-up moves a parent down only while
	// parent.CompareTo(key) > 0; sift-down follows the right child only when left.CompareTo(right) > 0, then sifts the
	// last element up from the hole. Same as the original NativeBinaryHeap<int2>.
	public struct NativeBinaryHeap<V> : IDisposable where V : struct
	{
		private readonly struct Element
		{
			public readonly int key;

			public readonly V value;

			public Element(int key, V value)
			{
				this.key = key;
				this.value = value;
			}
		}

		private readonly struct IntOrder : IOrder<int>
		{
			public int Minimum => int.MinValue;

			public int Maximum => int.MaxValue;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public int Compare(int lhs, int rhs)
			{
				return lhs.CompareTo(rhs);
			}
		}

		private NativeArray<Element> data;

		// Not readonly: the heap grows instead of writing past its buffer (the original has no bounds check there;
		// results are the same as long as it stays below its capacity).
		private int capacity;

		private readonly IntOrder order;

		private readonly Allocator allocator;

		public int Count { get; private set; }

		// The original also fills slots 1..capacity with Maximum (Clear); never read before written, so skipped here.
		public NativeBinaryHeap(int capacity, Allocator allocator)
		{
			this.capacity = capacity;
			this.allocator = allocator;
			order = default;
			Count = 0;
			data = new NativeArray<Element>(capacity + 2, allocator, NativeArrayOptions.UninitializedMemory);
			data[0] = new Element(order.Minimum, default);
			data[capacity + 1] = new Element(order.Maximum, default);
		}

		public void Clear()
		{
			Count = 0;
			for (int i = 1; i <= capacity; i++)
			{
				data[i] = new Element(order.Maximum, default);
			}
		}

		public void Enqueue(V value, int key)
		{
			Count++;
			if (Count > capacity)
			{
				Grow();
			}
			int i = Count;
			while (true)
			{
				int parent = i >> 1;
				Element p = data[parent];
				if (order.Compare(p.key, key) <= 0)
				{
					break;
				}
				data[i] = p;
				i = parent;
			}
			data[i] = new Element(key, value);
		}

		public V Dequeue()
		{
			V result = data[1].value;
			int last = Count;
			int hole = 1;
			int child = 2;
			while (child < last)
			{
				int smaller = order.Compare(data[child].key, data[child + 1].key) > 0 ? child + 1 : child;
				data[hole] = data[smaller];
				hole = smaller;
				child = smaller * 2;
			}
			Element moved = data[last];
			while (true)
			{
				int parent = hole >> 1;
				Element p = data[parent];
				if (order.Compare(p.key, moved.key) <= 0)
				{
					break;
				}
				data[hole] = p;
				hole = parent;
			}
			data[hole] = moved;
			data[last] = new Element(order.Maximum, default);
			Count = last - 1;
			return result;
		}

		private void Grow()
		{
			int newCapacity = capacity * 2;
			NativeArray<Element> grown = new NativeArray<Element>(newCapacity + 2, allocator, NativeArrayOptions.UninitializedMemory);
			NativeArray<Element>.Copy(data, grown, capacity + 1);
			grown[newCapacity + 1] = new Element(order.Maximum, default);
			data.Dispose();
			data = grown;
			capacity = newCapacity;
		}

		public void Dispose()
		{
			if (data.IsCreated)
			{
				data.Dispose();
			}
		}
	}
}
