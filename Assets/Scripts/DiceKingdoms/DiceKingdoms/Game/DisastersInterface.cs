using DiceKingdoms.Interface;

namespace DiceKingdoms.Game
{
	// Disasters phase HUD: the disaster gauge shows the local island's stored disaster points when the phase screen is
	// enabled and again when it is disabled (after the host reset them to 0).
	public class DisastersInterface : PhaseInterface<DisastersData, DisastersIslandState>
	{
		public DisasterGauge disasterGauge;

		public override bool AllowSkip => true;

		private void OnEnable()
		{
			RefreshGauge();
		}

		public override void Sync()
		{
		}

		private void OnDisable()
		{
			RefreshGauge();
		}

		private void RefreshGauge()
		{
			DisastersData data = Data;
			if (data == null || disasterGauge == null)
			{
				return;
			}
			Island island = data.Island;
			if (island == null || island.statistics == null)
			{
				return;
			}
			disasterGauge.Value = island.statistics.Storage.stored.disaster;
		}
	}
}
