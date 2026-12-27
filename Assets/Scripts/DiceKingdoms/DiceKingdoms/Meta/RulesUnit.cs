using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.UI;
using Utility.SoftFloat;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// One unit card of the Rules window: icon in the selected civilization's skin, name, common information
	/// (kill reward, lore) and effects (parry, arrow block, attack speed, ranged range and building damage).
	/// Rendered on enable and when the civilization changes.
	/// </summary>
	public class RulesUnit : MonoBehaviour
	{
		private static readonly Color LORE_COLOR = new Color(0.5f, 0.5f, 0.5f, 1f);

		[Header("References")]
		[SerializeField]
		private UnitStats unitStats;

		[SerializeField]
		private Image unitIcon;

		[SerializeField]
		private Label nameLabel;

		[SerializeField]
		private Label commonInformationLabel;

		[SerializeField]
		private Label effectsLabel;

		[SerializeField]
		[Header("Selection")]
		private Unit.Type unitType;

		private Rules rules;

		// The texts do not depend on the skin: they are built once per unit type; the icon follows the skin.
		private Unit.Type? builtType;

		private Civilization builtCivilization;

		private PlayerColor builtColor;

		private Unit.Type UnitType
		{
			set
			{
				PlayerSkins skins = rules.Skins;
				if (skins == null)
					return;
				PlayerColor color = rules.PlayerColor;
				if (builtType == value && skins.Civilization == builtCivilization && color == builtColor)
					return;
				bool sameCivilization = skins.Civilization == builtCivilization;
				builtCivilization = skins.Civilization;
				builtColor = color;
				unitIcon.sprite = skins.GetUnitVisualPrefab(value).Icon(color);
				// Built-in mods: the stats follow the civilization when unit-stat layers exist (ModCore's Rules screen context).
				bool layered = DiceKingdoms.Mods.ModUnitStats.Layers.Count > 0;
				if (builtType == value && (sameCivilization || !layered))
					return;
				builtType = value;

				nameLabel.SetText(new StructuredText($"{ITextElement.L(string.Format("unit.{0}.name", value))}"));
				UnitStats.Stats stats = DiceKingdoms.Mods.ModUnitStats.Resolve(unitStats[value], value, (int)skins.Civilization);
				commonInformationLabel.SetText(BuildCommonInformation(value, stats));
				effectsLabel.SetText(BuildEffects(stats));
			}
		}

		protected void Awake()
		{
			rules = GetComponentInParent<Rules>();
		}

		protected void OnEnable()
		{
			UnitType = unitType;
			rules.OnSkinsChange += Build;
		}

		protected void OnDisable()
		{
			rules.OnSkinsChange -= Build;
		}

		private void Build()
		{
			UnitType = unitType;
		}

		private static StructuredText BuildCommonInformation(Unit.Type type, UnitStats.Stats stats)
		{
			StructuredText.Builder builder = new StructuredText.Builder();
			DiceKingdoms.Game.Resource[] pool = stats.killRewardPool;
			if (pool.Length == 1)
			{
				ResourceAmount reward = default;
				reward[pool[0]] = 2;
				builder.Add($"{ITextElement.L("unit.rules.kill-reward")} {reward}");
			}
			else if (pool.Length > 1)
			{
				builder.Add($"{ITextElement.L("unit.rules.kill-reward-random")} ");
				for (int i = 0; i < pool.Length; i++)
				{
					if (i > 0)
						builder.Add($" {ITextElement.L("unit.rules.kill-reward-random.or")} ");
					builder.Add($"{pool[i]}");
				}
			}
			ITextElement.Localized lore = ITextElement.L(string.Format("unit.{0}.lore", type));
			builder.Add($"\n<i>{LORE_COLOR}{lore}{ITextElement.IStyle.IColor.End.INSTANCE}</i>");
			return builder.Build();
		}

		private static StructuredText BuildEffects(UnitStats.Stats stats)
		{
			StructuredText.Builder builder = new StructuredText.Builder();
			builder.Add($"{ITextElement.L("unit.rules.parry-chance", Percent(stats.parryChance))}\n");
			if (stats.blockArrowChance.Value > sfloat.Zero)
				builder.Add($"{ITextElement.L("unit.rules.block-arrow", Percent(stats.blockArrowChance))}\n");

			string speed = StructuredText.RenderFloat(1f / (stats.attackPeriod * 0.1f), 1);
			builder.Add($"{ITextElement.L("unit.rules.attack-speed", new StructuredText($"{speed}/s").ToTextElement)}\n");

			UnitStats.Ranged? ranged = stats.rangedOpt;
			if (ranged.HasValue)
			{
				UnitStats.Ranged value = ranged.Value;
				builder.Add($"{ITextElement.L("unit.rules.range", new StructuredText($"{value.range / 2} tiles").ToTextElement)}\n");
				int damage = value.projectile.BuildingDamage();
				builder.Add($"{ITextElement.L("unit.rules.building-damage", new StructuredText($"{damage}").ToTextElement)}\n");
			}
			return builder.Build();
		}

		// "{0}%" of the chance in percent, no decimals.
		private static ITextElement.Array Percent(UnitStats.Rational chance)
		{
			string percent = ((float)chance.Value * 100f).ToString("F0");
			return new StructuredText($"{percent}%").ToTextElement;
		}
	}
}
