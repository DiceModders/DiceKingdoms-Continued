using System;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Technology tree page of the Rules window: the selected civilization's tree, read only (nothing learnt,
	/// learnable or demo locked, clicks ignored). Rebuilt on enable and when the civilization changes.
	/// </summary>
	public class RulesTechnologyTree : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Technologies technologies;

		[SerializeField]
		private TechTreeInterface techTreeInterface;

		private Rules rules;

		private static readonly Func<Technology, bool> NEVER = _ => false;

		private static readonly Action<Technology> IGNORE_CLICK = _ => { };

		protected void Awake()
		{
			rules = GetComponentInParent<Rules>();
		}

		protected void OnEnable()
		{
			Build();
			rules.OnSkinsChange += Build;
		}

		protected void OnDisable()
		{
			rules.OnSkinsChange -= Build;
		}

		private void Build()
		{
			PlayerSkins skins = rules.Skins;
			if (skins == null)
				return;
			techTreeInterface.TechTree = technologies.TechTree(skins.Civilization);
			techTreeInterface.StoredResources = ResourceAmount.ZERO;
			techTreeInterface.IsTechnologyLearnt = NEVER;
			techTreeInterface.IsTechnologyLearnable = NEVER;
			techTreeInterface.IsTechnologyDemoLocked = NEVER;
			techTreeInterface.PlayerSkins = skins;
			techTreeInterface.PlayerColor = rules.PlayerColor;
			techTreeInterface.OnClickTechnology = IGNORE_CLICK;
			techTreeInterface.Populate();
		}
	}
}
