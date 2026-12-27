namespace DiceKingdoms.Network
{
	public class NetRef<T>
	{
		public ulong Id { get; set; }

		public T Value { get; set; }

		// Throws on a null reference, as in the original.
		public static implicit operator T(NetRef<T> netRef)
		{
			return netRef.Value;
		}
	}
}
