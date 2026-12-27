using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Holds the model variants of one nature tile kind as children; one active child is picked per tile.
	public class NatureVisualHub : MonoBehaviour
	{
		public NatureTile natureTile;

		[NonSerialized]
		private List<NatureVisual> visuals;

		// Active children, each tagged with a NatureVisual carrying this hub's tile kind.
		private void InitVisuals()
		{
			visuals = new List<NatureVisual>();
			Transform hub = transform;
			for (int i = 0; i < hub.childCount; i++)
			{
				Transform child = hub.GetChild(i);
				GameObject childObject = child.gameObject;
				if (!childObject.activeSelf)
				{
					continue;
				}
				if (!childObject.TryGetComponent(out NatureVisual visual))
				{
					visual = childObject.AddComponent<NatureVisual>();
				}
				visual.natureTile = natureTile;
				visuals.Add(visual);
			}
		}

		public NatureVisual SampleVisual(ref Unity.Mathematics.Random random)
		{
			if (visuals == null)
			{
				InitVisuals();
			}
			return random.NextSample<NatureVisual>(visuals);
		}
	}
}
