using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	public class ResizeRenderTextures : MonoBehaviour
	{
		[SerializeField]
		private RenderTexture[] renderTextures;

		private int2 resolution;

		private int2 CurrentResolution => default;

		protected void Start()
		{
		}

		protected void Update()
		{
		}

		protected void OnDestroy()
		{
		}

		private void AdjustSizes(int2 resolution)
		{
		}
	}
}
