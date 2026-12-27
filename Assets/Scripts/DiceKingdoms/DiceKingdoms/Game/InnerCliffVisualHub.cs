using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Utility;

namespace DiceKingdoms.Game
{
	// Holds the model variants of one inner cliff piece (key) as children.
	public class InnerCliffVisualHub : MonoBehaviour
	{
		public InnerCliff.Key key;

		[NonSerialized]
		private List<Transform> visuals;

		private void InitVisuals()
		{
			visuals = new List<Transform>();
			Transform hub = transform;
			for (int i = 0; i < hub.childCount; i++)
			{
				Transform child = hub.GetChild(i);
				if (child.gameObject.activeSelf)
				{
					visuals.Add(child);
				}
			}
		}

		public Transform SampleVisual(ref Unity.Mathematics.Random random)
		{
			if (visuals == null)
			{
				InitVisuals();
			}
			return random.NextSample<Transform>(visuals);
		}
	}
}
