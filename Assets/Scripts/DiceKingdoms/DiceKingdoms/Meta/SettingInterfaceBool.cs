using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>Toggle for a bool setting.</summary>
	public class SettingInterfaceBool : SettingInterface<bool>
	{
		[SerializeField]
		private Toggle toggle;

		public override bool Interactable
		{
			set
			{
				toggle.Interactable = value;
			}
		}

		protected void Awake()
		{
			toggle.onChange += OnToggleChange;
		}

		protected override void SetValue(bool value)
		{
			toggle.Value = value;
		}

		private void OnToggleChange(bool value)
		{
			setting.Value = value;
		}
	}
}
