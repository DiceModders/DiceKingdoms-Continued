using System.Collections;
using System.Collections.Generic;

namespace Utility.Collections
{
	// Rooted tree. BFS yields (parent, node) pairs, root first with a null parent, children in insertion order.
	// Enumeration yields the values depth first (node, then each child's subtree).
	public class Tree<T> : IEnumerable<T>, IEnumerable
	{
		public T Value { get; }

		public List<Tree<T>> Children { get; }

		public Tree(T value)
		{
			Value = value;
			Children = new List<Tree<T>>();
		}

		public IEnumerable<(Tree<T>, Tree<T>)> BFS()
		{
			Queue<(Tree<T> parent, Tree<T> current)> queue = new Queue<(Tree<T> parent, Tree<T> current)>();
			queue.Enqueue((null, this));
			while (queue.Count > 0)
			{
				(Tree<T> parent, Tree<T> current) = queue.Dequeue();
				yield return (parent, current);
				List<Tree<T>> children = current.Children;
				for (int i = 0; i < children.Count; i++)
				{
					queue.Enqueue((current, children[i]));
				}
			}
		}

		public IEnumerator<T> GetEnumerator()
		{
			yield return Value;
			foreach (Tree<T> child in Children)
			{
				foreach (T value in child)
				{
					yield return value;
				}
			}
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}
}
