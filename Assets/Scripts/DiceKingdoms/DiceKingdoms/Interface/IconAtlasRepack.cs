using System;
using Unity.Mathematics;
using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Interface
{
	public class IconAtlasRepack : MonoBehaviour
	{
		[Serializable]
		public struct ShadowData
		{
			public Color color;

			public int2 offset;
		}

		[Header("References")]
		[SerializeField]
		private Opt<ShadowData> shadow;

		public ShadowData? Shadow => null;
	}
}
