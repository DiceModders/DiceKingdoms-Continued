using Unity.Collections;

namespace Utility.AntiCheat
{
	public struct EncryptedStorage<TValue, TStore> where TValue : struct where TStore : INativeList<byte>
	{
		private static readonly byte staticKey;

		private byte key;

		private TStore store;

		public TValue Value
		{
			get
			{
				return default;
			}
			set
			{
			}
		}
	}
}
