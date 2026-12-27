using System;

namespace Utility.Collections
{
	public interface IOrder<T>
	{
		public readonly struct Instance : IOrder<T>
		{
			public readonly Func<T, T, int> compare;

			public readonly T minimum;

			public readonly T maximum;

			public T Minimum => default;

			public T Maximum => default;

			public Instance(Func<T, T, int> compare, T minimum, T maximum)
			{
				this.compare = null;
				this.minimum = default;
				this.maximum = default;
			}

			public int Compare(T lhs, T rhs)
			{
				return 0;
			}
		}

		T Minimum { get; }

		T Maximum { get; }

		int Compare(T lhs, T rhs);
	}
}
