using UnityEngine;
using UnityEngine.Assertions;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Parent of short-lived world effects (construction dust, leftover particles).
	public class TempEffects : MonoBehaviour
	{
		public static TempEffects Instance { get; private set; }

		protected void Awake()
		{
			Assert.IsNull(Instance, "There are only one instance of TempEffects.");
			Instance = this;
		}

		// Not in the original: lets the next scene's instance register without the assertion.
		protected void OnDestroy()
		{
			if (Instance == this)
			{
				Instance = null;
			}
		}

		// Last child first: pooled effects go back to their pool, others are destroyed.
		public void Clear()
		{
			Transform self = transform;
			while (self.childCount > 0)
			{
				Transform child = self.GetChild(self.childCount - 1);
				if (Pool.IsPooled(child))
				{
					Pool.Free(child);
				}
				else
				{
					DestroyImmediate(child.gameObject);
				}
			}
		}
	}
}
