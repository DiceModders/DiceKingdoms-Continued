using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;
using DiceKingdoms.Meta;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>A drop-down row for a Choice rule (the game's drop-down widget without its enum setting).</summary>
	public sealed class RuleChoiceWidget : AbstractSettingInterface
	{
		private Dropdown dropdown;

		internal void Init(Dropdown target) => dropdown = target;

		public override bool Interactable
		{
			set
			{
				if (dropdown != null) dropdown.Interactable = value;
			}
		}

		public override void BindSetting(SettingSet.ISetting setting)
		{
			// bound to its lobby rule by ModRows.Choice, not to a setting
		}
	}
}
