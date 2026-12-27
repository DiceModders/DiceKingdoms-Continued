using System;

namespace DiceKingdoms.Game
{
	// Equality is by Index.
	public class Team : IEquatable<Team>
	{
		public int Index { get; }

		public PlayerColor[] Colors { get; }

		public PlayerColor MainColor => Colors[0];

		// Links every color back to this team; a color can belong to one team only.
		public Team(int index, PlayerColor[] colors)
		{
			Index = index;
			Colors = colors;
			foreach (PlayerColor color in colors)
			{
				if (color.Team != null)
					throw new ArgumentException(string.Format("Color {0} already has a team ({1}).", color, color.Team));
				color.Team = this;
			}
		}

		public override string ToString()
		{
			return string.Format("Team_{0}", Colors[0]);
		}

		// Teams lobby setting on: same team; off: same player.
		public static bool Same(Player lhs, Player rhs)
		{
			if (lhs is null || rhs is null)
				return false;
			if (lhs.GameState.LobbySettings.Teams)
				return lhs.Team == rhs.Team;
			return lhs == rhs;
		}

		public static bool Different(Player lhs, Player rhs)
		{
			return !Same(lhs, rhs);
		}

		public bool Equals(Team other)
		{
			if (other is null)
				return false;
			return ReferenceEquals(this, other) || Index == other.Index;
		}

		public override bool Equals(object obj)
		{
			if (obj is null)
				return false;
			if (ReferenceEquals(this, obj))
				return true;
			return obj.GetType() == GetType() && Index == ((Team)obj).Index;
		}

		public override int GetHashCode()
		{
			return Index;
		}

		public static bool operator ==(Team left, Team right)
		{
			return Equals(left, right);
		}

		public static bool operator !=(Team left, Team right)
		{
			return !Equals(left, right);
		}
	}
}
