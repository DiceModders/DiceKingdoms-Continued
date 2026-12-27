using System;
using System.Collections.Generic;
using DiceKingdoms.Interface;

namespace DiceKingdoms.Game
{
	// Build phase. Host at sync: every stored action of an island that is not previewed on the host is checked and
	// applied now (previewed islands already applied theirs while planning); the successful ones are logged.
	public class BuildPhase : TurnPhase<BuildData, BuildIslandState>
	{
		private readonly Dictionary<BuildingType, int> buildingTypeCount = new Dictionary<BuildingType, int>();

		private readonly List<(Island island, Technology technology)> learntTechnologies = new List<(Island island, Technology technology)>();

		// Rebuild: reused buffer for the log line's type order (the original sorted with LINQ OrderBy).
		private readonly List<KeyValuePair<BuildingType, int>> sortedCounts = new List<KeyValuePair<BuildingType, int>>();

		// Every machine at enter.
		public override void Reset()
		{
			buildingTypeCount.Clear();
		}

		// Host. Islands in GameState.islands order, actions in planning order. Log: "<player> <hammer> " then
		// " <building>×<count>" per type sorted by BuildingTypeName; afterwards per island "<player> <culture> " then
		// "<technology> " per learnt technology.
		protected override void ApplyChanges(Action done)
		{
			learntTechnologies.Clear();
			Log log = GameState.log;
			foreach (Island island in GameState.islands)
			{
				buildingTypeCount.Clear();
				BuildData data = Data(island);
				List<BuildData.Action> actions = data.State.Actions;
				bool preview = data.Preview;
				for (int i = 0; i < actions.Count; i++)
				{
					BuildData.Action action = actions[i];
					if (!preview && !data.DoAction(ref action))
					{
						continue;
					}
					switch (action.type)
					{
						case BuildData.Action.Type.PLACE_BUILDING:
							Count(action.building.type);
							break;
						case BuildData.Action.Type.PLACE_BUILDING_BULK:
							for (int b = 0; b < action.buildings.Length; b++)
							{
								Count(action.buildings[b].type);
							}
							break;
						case BuildData.Action.Type.LEARN_TECHNOLOGY:
							learntTechnologies.Add((island, action.technology));
							break;
					}
				}
				if (buildingTypeCount.Count > 0)
				{
					Player owner = island.Owner;
					StructuredText.Builder builder = new StructuredText.Builder();
					builder.Add($"{owner} {Resource.HAMMER} ");
					SortCounts();
					for (int i = 0; i < sortedCounts.Count; i++)
					{
						KeyValuePair<BuildingType, int> pair = sortedCounts[i];
						builder.Add($" {(pair.Key, owner)}×{pair.Value}");
					}
					log.AddMessage(builder.Build());
				}
			}
			foreach (Island island in GameState.islands)
			{
				bool any = false;
				for (int i = 0; i < learntTechnologies.Count; i++)
				{
					if (learntTechnologies[i].island == island)
					{
						any = true;
						break;
					}
				}
				if (!any)
				{
					continue;
				}
				Player owner = island.Owner;
				StructuredText.Builder builder = new StructuredText.Builder();
				builder.Add($"{owner} {Resource.CULTURE} ");
				for (int i = 0; i < learntTechnologies.Count; i++)
				{
					if (learntTechnologies[i].island == island)
					{
						builder.Add($"{(learntTechnologies[i].technology, owner)} ");
					}
				}
				log.AddMessage(builder.Build());
			}
			done();
		}

		private void Count(BuildingType type)
		{
			buildingTypeCount.TryGetValue(type, out int count);
			buildingTypeCount[type] = count + 1;
		}

		// Stable insertion sort by BuildingTypeName (names are unique per type).
		private void SortCounts()
		{
			sortedCounts.Clear();
			foreach (KeyValuePair<BuildingType, int> pair in buildingTypeCount)
			{
				int j = sortedCounts.Count;
				sortedCounts.Add(pair);
				while (j > 0 && sortedCounts[j - 1].Key.name > pair.Key.name)
				{
					sortedCounts[j] = sortedCounts[j - 1];
					j--;
				}
				sortedCounts[j] = pair;
			}
		}
	}
}
