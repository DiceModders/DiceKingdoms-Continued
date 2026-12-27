using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;

namespace DiceKingdoms.Interface
{
	// Circles of the tower range (range / 2 tiles, centred on the combat grid offset) and of a modifier-in-range
	// building's range, around the building being placed or selected.
	public class RangeIndicator : BuildingIndicator
	{
		[SerializeField]
		[Header("Constants")]
		private float pointPeriod;

		[FormerlySerializedAs("lineMesh")]
		[SerializeField]
		[Header("References")]
		private LineMesh lineMeshTower;

		[SerializeField]
		private LineMesh lineMeshApplyModifier;

		private float? currentRangeTower;

		private float? currentRangeApplyModifier;

		// Rebuilds the circle only when the range changes: ceil(2 pi r / pointPeriod) segments, points (r cos, 0, r sin).
		private void SetRange(LineMesh lineMesh, ref float? currentRange, float? range)
		{
			if (currentRange.GetValueOrDefault() == range.GetValueOrDefault() && currentRange.HasValue == range.HasValue)
			{
				return;
			}
			currentRange = range;
			if (!range.HasValue)
			{
				lineMesh.gameObject.SetActive(false);
				return;
			}
			lineMesh.gameObject.SetActive(true);
			float radius = range.GetValueOrDefault();
			int count = (int)math.ceil(radius * (2f * math.PI) / pointPeriod);
			lineMesh.localPositions.Clear();
			for (int i = 0; i <= count; i++)
			{
				float angle = ((float)i / count + (float)i / count) * math.PI;
				lineMesh.localPositions.Add(new float3(radius * math.cos(angle), radius * 0f, radius * math.sin(angle)));
			}
			lineMesh.Generate();
		}

		private void SetCenter(LineMesh lineMesh, float3 center)
		{
			lineMesh.transform.position = center;
		}

		// Rebuild: positions are only written when the selection moved (placers call this every frame).
		private Selected? lastSelected;

		protected override void OnSelectedChange(Selected? selected)
		{
			if (!selected.HasValue)
			{
				lastSelected = null;
				SetRange(lineMeshTower, ref currentRangeTower, null);
				SetRange(lineMeshApplyModifier, ref currentRangeApplyModifier, null);
				return;
			}
			if (SameSelected(lastSelected, selected))
			{
				return;
			}
			lastSelected = selected;
			Selected s = selected.GetValueOrDefault();
			BuildingType type = s.BuildingType;
			Island island = s.Island;
			GridTransform transform = s.Transform;
			if (type != null && type.tower.hasValue)
			{
				BuildingType.Tower tower = type.tower.value.ForIsland(island);
				SetRange(lineMeshTower, ref currentRangeTower, tower.range / 2);
				int2 offset = transform.TransformVector(tower.combatGridOffset);
				float2 local = new float2(transform.position.x + offset.x * 0.5f, transform.position.y + offset.y * 0.5f);
				SetCenter(lineMeshTower, island.grid.transform.TransformPoint(new Vector3(local.x, 0f, local.y)));
			}
			else
			{
				SetRange(lineMeshTower, ref currentRangeTower, null);
			}
			if (type is BuildingTypeApplyModifierInRange modifierInRange)
			{
				SetRange(lineMeshApplyModifier, ref currentRangeApplyModifier, modifierInRange.Range);
				SetCenter(lineMeshApplyModifier, island.grid.transform.TransformPoint(new Vector3(transform.position.x, 0f, transform.position.y)));
			}
			else
			{
				SetRange(lineMeshApplyModifier, ref currentRangeApplyModifier, null);
			}
		}
	}
}
