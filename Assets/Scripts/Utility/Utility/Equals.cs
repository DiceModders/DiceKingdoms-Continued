using System;

namespace Utility
{
	public readonly struct Equals<T> : IPredicate<T> where T : IEquatable<T>
	{
		private readonly T value;

		public Equals(T value)
		{
			this.value = default;
		}

		public bool Invoke(T value)
		{
			return false;
		}
	}
}
