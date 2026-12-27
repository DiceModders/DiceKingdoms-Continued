using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>Lobby team column header: team name label and a bar in the team's main color.</summary>
	public class StartGameTeamHeader : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private Label label;

		[SerializeField]
		private Image verticalBar;

		private readonly StatefulText<Team> statefulLabel = new StatefulText<Team>(null, Render);

		public Team Team
		{
			set
			{
				statefulLabel.State = value;
				verticalBar.color = value.MainColor.Color;
			}
		}

		private static StructuredText Render(Team team)
		{
			return team == null ? StructuredText.EMPTY : new StructuredText((System.FormattableString)$"{team}");
		}

		protected void Awake()
		{
			statefulLabel.Bind(label);
		}
	}
}
