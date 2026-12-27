using System;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Audio;

namespace DiceKingdoms.Meta
{
	[Serializable]
	public class AudioSettings : SettingSet
	{
		/// <summary>
		/// Slider 0..100 driving one exposed mixer parameter:
		/// dB = clamp(20 * log10(value / 100) + offsetDb, -80, 0) (0 % and NaN give -80 dB).
		/// </summary>
		[Serializable]
		public class VolumeSetting : Setting<float>
		{
			public const float MIN = 0f;

			public const float MAX = 100f;

			private const float MIN_DB = -80f;

			private const float MAX_DB = 0f;

			[SerializeField]
			private AudioMixer mixer;

			[SerializeField]
			private string volumeField;

			[SerializeField]
			private float offsetDb;

			public VolumeSetting()
				: base((Action<float>)null)
			{
				apply = ApplyVolume;
				Range = new Range<float>(MIN, MAX);
			}

			private void ApplyVolume(float value)
			{
				float db = 20f * Mathf.Log10((value - MIN) / (MAX - MIN)) + offsetDb;
				if (!(db >= MIN_DB))
					db = MIN_DB;
				else if (db > MAX_DB)
					db = MAX_DB;
				if (mixer != null)
					mixer.SetFloat(volumeField, db);
			}
		}

		[InspectorName("main")]
		[UsedImplicitly]
		[Header("volume")]
		public VolumeSetting mainVolume;

		[InspectorName("effects")]
		[UsedImplicitly]
		public VolumeSetting effectsVolume;

		[UsedImplicitly]
		[InspectorName("music")]
		public VolumeSetting musicVolume;

		[UsedImplicitly]
		[InspectorName("ambient")]
		public VolumeSetting ambientVolume;

		[InspectorName("interface")]
		[UsedImplicitly]
		public VolumeSetting interfaceVolume;
	}
}
