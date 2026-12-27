namespace Utility
{
	public interface IPredicate<in T>
	{
		bool Invoke(T value);
	}
}
