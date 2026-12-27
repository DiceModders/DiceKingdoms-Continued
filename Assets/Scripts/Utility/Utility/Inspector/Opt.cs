using System;
using System.Collections.Generic;

namespace Utility.Inspector
{
	/// <summary>Serializable optional value (Unity cannot serialize Nullable&lt;T&gt;).</summary>
	[Serializable]
	public struct Opt<T> : IEquatable<Opt<T>> where T : struct
	{
		public bool hasValue;

		public T value;

		public bool Equals(Opt<T> other) =>
			hasValue == other.hasValue && EqualityComparer<T>.Default.Equals(value, other.value);

		public override bool Equals(object obj) => obj is Opt<T> other && Equals(other);

		public override int GetHashCode() => HashCode.Combine(hasValue, value);

		public static bool operator ==(Opt<T> left, Opt<T> right) => left.Equals(right);

		public static bool operator !=(Opt<T> left, Opt<T> right) => !left.Equals(right);

		public static implicit operator T?(Opt<T> value) => value.hasValue ? value.value : (T?)null;

		public static implicit operator Opt<T>(T? value) =>
			new Opt<T> { hasValue = value.HasValue, value = value.GetValueOrDefault() };
	}
}
