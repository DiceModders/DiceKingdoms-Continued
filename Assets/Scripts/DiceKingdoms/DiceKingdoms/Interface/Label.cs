using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace DiceKingdoms.Interface
{
	/// <summary>TextMeshPro text showing a <see cref="StructuredText"/>; re-rendered when the selected locale changes.</summary>
	public class Label : MonoBehaviour
	{
		[SerializeField]
		private TextMeshProUGUI visual;

		private StructuredText text;

		private LocalizationSettings localizationSettings;

		private Action<Locale> onSelectedLocaleChanged;

		public StructuredText Text
		{
			get
			{
				return text;
			}
			set
			{
				SetText(value);
			}
		}

		public Color Color
		{
			get
			{
				return visual.color;
			}
			set
			{
				visual.color = value;
			}
		}

		public float Alpha
		{
			get
			{
				return visual.alpha;
			}
			set
			{
				visual.alpha = value;
			}
		}

		public void SetText(StructuredText text)
		{
			this.text = text;
			visual.text = text != null ? text.Render() : string.Empty;
		}

		protected void OnEnable()
		{
			StructuredTextStaticReferences refs = StructuredTextStaticReferences.instance;
			localizationSettings = refs != null ? refs.LocalizationSettings : null;
			if (localizationSettings != null)
				localizationSettings.OnSelectedLocaleChanged += onSelectedLocaleChanged ??= OnSelectedLocaleChanged;
			// Catch up with a locale change made while disabled (render is cached per locale).
			if (text != null)
				visual.text = text.Render();
		}

		protected void OnDisable()
		{
			if (localizationSettings != null && onSelectedLocaleChanged != null)
				localizationSettings.OnSelectedLocaleChanged -= onSelectedLocaleChanged;
			localizationSettings = null;
		}

		private void OnSelectedLocaleChanged(Locale locale)
		{
			if (text != null)
				visual.text = text.Render();
		}
	}
}
