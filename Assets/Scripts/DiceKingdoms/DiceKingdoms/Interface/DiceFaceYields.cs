using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.Assertions;

namespace DiceKingdoms.Interface
{
	// Resource icons printed on one face of a die (editor-time: SetYields fills the prefab; at runtime the harvest
	// screen reads `icons` to know which icon flies where). PRES.
	public class DiceFaceYields : MonoBehaviour
	{
		[Serializable]
		public struct Icon
		{
			public Resource resource;

			public Transform transform;

			public Sprite iconOverride;
		}

		private const float L = 0.008f;

		// Icons stand slightly above the face, each one a bit higher than the previous.
		private const float DEPTH_STEP = 0.0001f;

		private static readonly Vector2[] p =
		{
			new Vector2(0f, 0f),
			new Vector2(-L, L),
			new Vector2(L, -L),
			new Vector2(L, L),
			new Vector2(-L, -L)
		};

		private static readonly Resource[] resources = (Resource[])Enum.GetValues(typeof(Resource));

		[Header("References")]
		[SerializeField]
		private Transform yieldsHolder;

		[SerializeField]
		private Transform foodYieldIconPrefab;

		[SerializeField]
		private Transform woodYieldIconPrefab;

		[SerializeField]
		private Transform stoneYieldIconPrefab;

		[SerializeField]
		private Transform goldYieldIconPrefab;

		[SerializeField]
		private Transform hammerYieldIconPrefab;

		[SerializeField]
		private Transform cultureYieldIconPrefab;

		[SerializeField]
		private Transform militaryYieldIconPrefab;

		[SerializeField]
		private Transform disasterYieldIconPrefab;

		public List<Icon> icons;

		// Pip layout: 1 = centre, 2 = diagonal, 3 = diagonal + centre, 4 = corners, 5 = corners + centre.
		private static Vector2 P(int index, int total)
		{
			return p[(index + (total - 1) * total / 2) % 5];
		}

		private Transform YieldPrefab(Resource resource)
		{
			switch (resource)
			{
				case Resource.FOOD:
					return foodYieldIconPrefab;
				case Resource.WOOD:
					return woodYieldIconPrefab;
				case Resource.STONE:
					return stoneYieldIconPrefab;
				case Resource.GOLD:
					return goldYieldIconPrefab;
				case Resource.HAMMER:
					return hammerYieldIconPrefab;
				case Resource.CULTURE:
					return cultureYieldIconPrefab;
				case Resource.MILITARY:
					return militaryYieldIconPrefab;
				case Resource.DISASTER:
					return disasterYieldIconPrefab;
				default:
					throw new ArgumentOutOfRangeException(nameof(resource), resource, null);
			}
		}

		// Rebuilds the icons of the face: one icon per resource point, resource order; scale x2 for one icon, x1.5 for
		// two; food and military icons are mirrored when the face has 3 icons.
		public void SetYields(ResourceAmount yields)
		{
			icons.Clear();
			while (yieldsHolder.childCount > 0)
			{
				DestroyImmediate(yieldsHolder.GetChild(0).gameObject);
			}
			int total = yields.Total;
			Assert.IsTrue(total < 6, "yields.Count <= 5");
			float scale = total == 1 ? 2f : total == 2 ? 1.5f : 1f;
			int index = 0;
			for (int r = 0; r < resources.Length; r++)
			{
				Resource resource = resources[r];
				for (int n = 0; n < yields[resource]; n++)
				{
					Transform icon = Instantiate(YieldPrefab(resource), yieldsHolder);
					icons.Add(new Icon { resource = resource, transform = icon, iconOverride = null });
					Vector2 position = P(index, total);
					icon.localPosition = new Vector3(position.x, position.y, -(index + 1) * DEPTH_STEP);
					if ((resource == Resource.FOOD || resource == Resource.MILITARY) && total == 3)
					{
						Vector3 mirrored = icon.localScale;
						mirrored.x = -mirrored.x;
						icon.localScale = mirrored;
					}
					icon.localScale *= scale;
					index++;
				}
			}
		}
	}
}
