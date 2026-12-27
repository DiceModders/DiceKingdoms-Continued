using UnityEngine;

namespace DiceKingdoms.Game
{
	[CreateAssetMenu(fileName = "Disasters", menuName = "Dice-Kingdoms/Disasters", order = 0)]
	public class Disasters : ScriptableObject
	{
		[Header("Disasters")]
		public Starvation starvation;

		public Robbers robbers;

		public Disease disease;

		public Lightning lightning;

		public Fire fire;

		public Thunderstorm thunderstorm;

		public Revolt revolt;

		public Tornado tornado;

		public Plague plague;

		public Satanism satanism;

		public Pirates pirates;

		public Tsunami tsunami;

		public Meteorite meteorite;

		public Disaster[] Values { get; private set; }

		// Values order is the network index of a disaster: declaration order, then stable sort by threshold.
		private void Init()
		{
			Values = new Disaster[]
			{
				starvation, robbers, disease, lightning, fire, thunderstorm, revolt,
				tornado, plague, satanism, pirates, tsunami, meteorite
			};
			System.Array.Sort(Values, (lhs, rhs) => lhs.threshold.CompareTo(rhs.threshold));
		}

		private void OnEnable()
		{
			Init();
		}
	}
}
