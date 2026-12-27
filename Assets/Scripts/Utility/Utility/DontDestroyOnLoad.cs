using UnityEngine;

namespace Utility
{
	public class DontDestroyOnLoad : MonoBehaviour
	{
		protected void Awake()
		{
			Object.DontDestroyOnLoad(gameObject);
		}
	}
}
