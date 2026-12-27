using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Utils
{
	public static class G_ExtensionMethods
	{
		public static List<GameObject> SetAllActive(this List<GameObject> gameObjects, bool active)
		{
			for (int i = 0; i < gameObjects.Count; i++)
			{
				gameObjects[i].SetActive(active);
			}
			return gameObjects;
		}

		public static List<Image> SetOneActive(this List<Image> images, int active)
		{
			for (int i = 0; i < images.Count; i++)
			{
				images[i].gameObject.SetActive(i == active);
			}
			return images;
		}

		public static List<Image> SetAllActive(this List<Image> images, bool active)
		{
			for (int i = 0; i < images.Count; i++)
			{
				images[i].gameObject.SetActive(active);
			}
			return images;
		}
	}
}
