using UnityEngine;
using Utility.Inspector;

namespace DiceKingdoms.Interface
{
	public class SkinVariant : MonoBehaviour
	{
		public Opt<Biome> biome;

		public Opt<Civilization> civilization;

		public string variant;
	}
}
