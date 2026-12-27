namespace Utility.Collections
{
	public struct BinaryHeap<K, V>
	{
		private readonly struct Element
		{
			public readonly K key;

			public readonly V value;

			public Element(K key, V value)
			{
				this.key = default;
				this.value = default;
			}
		}

		private readonly Element[] data;

		private readonly int capacity;

		private readonly IOrder<K> order;

		public int Count { get; private set; }

		public BinaryHeap(int capacity, IOrder<K> order)
		{
			data = null;
			this.capacity = 0;
			this.order = null;
			Count = 0;
		}

		public void Clear()
		{
		}

		public void Enqueue(V value, K key)
		{
		}

		public V Dequeue()
		{
			return default;
		}

		public bool Contains(V value)
		{
			return false;
		}
	}
}
