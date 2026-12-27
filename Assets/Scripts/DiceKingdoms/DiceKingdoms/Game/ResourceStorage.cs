namespace DiceKingdoms.Game
{
	public readonly struct ResourceStorage
	{
		public readonly ResourceAmount stored;

		public readonly ResourceAmount capacity;

		public ResourceStorage(ResourceAmount stored, ResourceAmount capacity)
		{
			this.stored = stored;
			this.capacity = capacity;
		}

		// New capacity; stored is clamped down to it per resource.
		public ResourceStorage WithCapacity(ResourceAmount capacity)
		{
			return new ResourceStorage(ResourceAmount.Min(stored, capacity), capacity);
		}

		// No clamp.
		public ResourceStorage WithStored(ResourceAmount stored)
		{
			return new ResourceStorage(stored, capacity);
		}

		public override string ToString()
		{
			return string.Format("{0}/{1}", stored, capacity);
		}
	}
}
