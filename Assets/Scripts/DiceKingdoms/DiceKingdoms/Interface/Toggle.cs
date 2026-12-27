using System;
using UnityEngine;
using UnityEngine.Events;

namespace DiceKingdoms.Interface
{
	/// <summary>UGUI toggle wrapper: onChange on every change, click sound only for user changes (not Value sets).</summary>
	public class Toggle : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private UnityEngine.UI.Toggle toggle;

		[SerializeField]
		private Label label;

		[SerializeField]
		[Header("Sounds")]
		private Sound clickSound;

		public Action<bool> onChange = NoChange;

		private bool externalChange;

		private UnityAction<bool> onToggleChanged;

		public bool Value
		{
			get
			{
				return toggle.isOn;
			}
			set
			{
				externalChange = true;
				toggle.isOn = value;
				externalChange = false;
			}
		}

		public bool Interactable
		{
			get
			{
				return toggle.interactable;
			}
			set
			{
				toggle.interactable = value;
			}
		}

		public Label Label => label;

		private static void NoChange(bool _)
		{
		}

		protected void Awake()
		{
			toggle.onValueChanged.AddListener(onToggleChanged ??= OnToggleChanged);
		}

		private void OnToggleChanged(bool value)
		{
			if (!externalChange && AudioSources.instance != null)
				AudioSources.instance.Play(clickSound, null);
			onChange?.Invoke(value);
		}
	}
}
