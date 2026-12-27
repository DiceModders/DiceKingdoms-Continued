using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Environment
{
	// Spot a seagull can land on (one seagull at a time). Enabled spots are listed in `instances`.
	public class SeagullPointOfInterest : MonoBehaviour
	{
		[Header("Constants")]
		public float weight;

		private bool occupied;

		private Seagull occupant;

		public static readonly List<SeagullPointOfInterest> instances = new List<SeagullPointOfInterest>();

		public bool Occupied => occupied;

		public float3 Position => transform.position;

		public void Occupy(Seagull seagull)
		{
			if (occupied)
			{
				throw new ArgumentException("POI already occupied.");
			}
			occupied = true;
			occupant = seagull;
		}

		public void Leave(Seagull seagull)
		{
			if (seagull != occupant)
			{
				throw new ArgumentException("Was not occupying this POI.");
			}
			occupied = false;
			occupant = null;
		}

		protected void OnEnable()
		{
			occupied = false;
			occupant = null;
			instances.Add(this);
		}

		// A seagull sitting here takes off; one flying here picks another target when it arrives.
		protected void OnDisable()
		{
			if (occupant != null)
			{
				occupant.OnPointOfInterestRemoved();
			}
			occupied = false;
			occupant = null;
			instances.Remove(this);
		}
	}
}
