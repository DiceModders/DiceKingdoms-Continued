using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Interface.Particles
{
	// Resource icon particle (world gains/losses). For the local player its end plays the resource or disaster sound,
	// and a disaster point also moves the HUD disaster gauge by one.
	public class ResourceParticle : IconParticle
	{
		[Header("Sprites")]
		[SerializeField]
		private ResourceIcons resourceIcons;

		[Header("Sounds")]
		[SerializeField]
		private Sound resourceSound;

		[SerializeField]
		private Sound disasterSound;

		private Resource resource;

		private bool isForLocalPlayer;

		private DisasterGauge disasterGauge;

		public Resource Resource
		{
			set
			{
				Sprite = resourceIcons[value];
				resource = value;
			}
		}

		public bool IsForLocalPlayer
		{
			set
			{
				isForLocalPlayer = value;
			}
		}

		protected new void Awake()
		{
			base.Awake();
			global::DiceKingdoms.Interface.Interface hud = FindFirstObjectByType<global::DiceKingdoms.Interface.Interface>(FindObjectsInactive.Include);
			disasterGauge = hud.GetComponentInChildren<DisasterGauge>(true);
		}

		protected override void OnEnd()
		{
			if (!isForLocalPlayer)
			{
				return;
			}
			audioSources.Play(resource == Resource.DISASTER ? disasterSound : resourceSound, null);
			if (resource == Resource.DISASTER)
			{
				disasterGauge.Value = disasterGauge.Value + 1;
			}
		}
	}
}
