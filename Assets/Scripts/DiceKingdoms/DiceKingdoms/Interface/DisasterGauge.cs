using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	// HUD disaster gauge: the local island's disaster points as a filled section of a gauge as long as the highest
	// disaster threshold, with one marker per disaster (threshold >= 0) half way between its threshold and the
	// previous one. The marker of the last threshold reached is selected; with multi-meteor the last disaster shows
	// "×(points - threshold + 1)".
	public class DisasterGauge : MonoBehaviour
	{
		[SerializeField]
		[Header("Constants")]
		private float iconsOffset;

		[Header("References")]
		[SerializeField]
		private Gauge gauge;

		[SerializeField]
		private DisasterGaugeDisasterIcon disasterIconPrefab;

		[SerializeField]
		private RectTransform iconsHolder;

		[SerializeField]
		private Image skullIcon;

		[SerializeField]
		private ColorPalette colorPalette;

		[SerializeField]
		private Disasters disasters;

		private GameState gameState;

		private int value;

		private List<DisasterGaugeDisasterIcon> icons;

		private List<int> thresholds;

		public Image SkullIcon => skullIcon;

		public int Value
		{
			get
			{
				return value;
			}
			set
			{
				this.value = value;
				gauge.interSections[0] = value < gauge.size ? value : gauge.size;
				gauge.SetDirty();
				if (thresholds == null)
				{
					return;
				}
				int selected = -1;
				for (int i = thresholds.Count - 1; i >= 0; i--)
				{
					if (thresholds[i] <= value)
					{
						selected = i;
						break;
					}
				}
				for (int i = 0; i < icons.Count; i++)
				{
					DisasterGaugeDisasterIcon icon = icons[i];
					icon.Selected = i == selected;
					int multiplier = 0;
					if (i == selected)
					{
						multiplier = gameState.LobbySettings.MultiMeteor && i == icons.Count - 1 ? value - thresholds[selected] + 1 : 1;
					}
					icon.Multiplier = multiplier;
				}
			}
		}

		protected void Awake()
		{
			Value = 0;
			gameState = FindFirstObjectByType<GameState>();
		}

		protected void Start()
		{
			Disaster[] values = disasters.Values;
			int size = int.MinValue;
			for (int i = 0; i < values.Length; i++)
			{
				if (values[i].threshold > size)
				{
					size = values[i].threshold;
				}
			}
			gauge.size = size;
			gauge.SetDirty();
			icons = new List<DisasterGaugeDisasterIcon>();
			thresholds = new List<int>();
			Color selfColor = colorPalette.Texture.GetPixel(1, 6);
			Color othersColor = colorPalette.Texture.GetPixel(1, 2);
			int previousThreshold = 0;
			for (int i = 0; i < values.Length; i++)
			{
				Disaster disaster = values[i];
				if (disaster.threshold < 0)
				{
					continue;
				}
				DisasterGaugeDisasterIcon icon = Instantiate(disasterIconPrefab, iconsHolder);
				int side = disaster.affectedOthers > 0 ? 1 : -1;
				RectTransform rect = icon.GetComponent<RectTransform>();
				rect.anchoredPosition = new Vector2(side * iconsOffset, (gauge.ScreenPos(disaster.threshold) + gauge.ScreenPos(previousThreshold)) * 0.5f);
				icon.Icon = disaster.icon;
				icon.SideSign = side;
				ITextElement affects;
				if (disaster.AffectsOthers)
				{
					affects = disaster.affectedOthers == 99 ? ITextElement.L("disaster.affects-all-other") : ITextElement.L("disaster.affects-other", new ITextElement.Integer { value = disaster.affectedOthers });
				}
				else
				{
					affects = ITextElement.L("disaster.affects-self");
				}
				ITextElement color = new ITextElement.IStyle.IColor.Start { color = disaster.AffectsOthers ? othersColor : selfColor };
				icon.Text = new StructuredText($"<size=130%>{disaster} {ITextElement.L("disaster." + disaster.name + ".name")}\n<size=100%>{ITextElement.L("disaster." + disaster.name + ".tooltip")}\n{color}{affects}{ITextElement.IStyle.IColor.End.INSTANCE}");
				previousThreshold = disaster.threshold;
				icons.Add(icon);
				thresholds.Add(disaster.threshold);
			}
		}
	}
}
