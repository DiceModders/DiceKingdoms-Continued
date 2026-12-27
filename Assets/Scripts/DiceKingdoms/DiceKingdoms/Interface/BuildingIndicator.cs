using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// Base of the range/effect indicators shown for the building being placed or selected. Several tools share one
	// indicator through Clients; a client's Cancel only clears the indicator if nobody selected something since.
	public abstract class BuildingIndicator : MonoBehaviour
	{
		protected readonly struct Selected
		{
			public Island Island { get; }

			public BuildingType BuildingType { get; }

			public GridTransform Transform { get; }

			public bool Placing { get; }

			public Selected(Island island, BuildingType buildingType, GridTransform transform, bool placing)
			{
				Island = island;
				BuildingType = buildingType;
				Transform = transform;
				Placing = placing;
			}
		}

		private readonly struct SelectedCancel
		{
			private long Epoch { get; }

			private BuildingIndicator BuildingIndicator { get; }

			public SelectedCancel(long epoch, BuildingIndicator buildingIndicator)
			{
				Epoch = epoch;
				BuildingIndicator = buildingIndicator;
			}

			public void Cancel()
			{
				if (Epoch == BuildingIndicator.selectedEpoch)
				{
					BuildingIndicator.SetSelected(null);
				}
			}
		}

		public class Client
		{
			private readonly BuildingIndicator buildingIndicator;

			private SelectedCancel? selectedCancel;

			public Client(BuildingIndicator buildingIndicator)
			{
				this.buildingIndicator = buildingIndicator;
			}

			public void SetSelected(Island island, BuildingType buildingType, GridTransform transform, bool placing)
			{
				selectedCancel = buildingIndicator.SetSelected(island, buildingType, transform, placing);
			}

			public void Cancel()
			{
				if (selectedCancel.HasValue)
				{
					selectedCancel.Value.Cancel();
				}
				selectedCancel = null;
			}
		}

		private long selectedEpoch;

		protected Selected? selected;

		protected abstract void OnSelectedChange(Selected? selected);

		private void SetSelected(Selected? selected)
		{
			this.selected = selected;
			OnSelectedChange(selected);
		}

		private SelectedCancel SetSelected(Island island, BuildingType buildingType, GridTransform transform, bool placing)
		{
			selectedEpoch++;
			SetSelected(new Selected(island, buildingType, transform, placing));
			return new SelectedCancel(selectedEpoch, this);
		}

		public Client NewClient()
		{
			return new Client(this);
		}

		// Rebuild: lets subclasses skip the per-frame recomputation when nothing changed.
		protected static bool SameSelected(Selected? a, Selected? b)
		{
			if (a.HasValue != b.HasValue)
			{
				return false;
			}
			if (!a.HasValue)
			{
				return true;
			}
			Selected x = a.GetValueOrDefault();
			Selected y = b.GetValueOrDefault();
			return x.Island == y.Island && x.BuildingType == y.BuildingType && x.Transform.Equals(y.Transform) && x.Placing == y.Placing;
		}
	}
}
