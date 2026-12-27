using UnityEngine;
using UnityEngine.Audio;

namespace DiceKingdoms.Interface
{
	/// <summary>Clip set with random volume/pitch ranges, played through <see cref="AudioSources"/>.</summary>
	[CreateAssetMenu(fileName = "Sound", menuName = "Dice-Kingdoms/Sound", order = 1)]
	public class Sound : ScriptableObject
	{
		public AudioClip[] clips;

		public AudioMixerGroup mixerGroup;

		public float minVolume;

		public float maxVolume;

		public float minPitch;

		public float maxPitch;

		public bool loop;

		/// <summary>At least one clip and no missing clip.</summary>
		public bool Valid
		{
			get
			{
				if (clips == null || clips.Length == 0)
					return false;
				for (int i = 0; i < clips.Length; i++)
				{
					if (clips[i] == null)
						return false;
				}
				return true;
			}
		}
	}
}
