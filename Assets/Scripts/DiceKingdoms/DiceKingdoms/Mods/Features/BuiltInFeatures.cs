using System;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// Installs the built-in features before the first scene loads (the mods did it in their plugin Load). Installing a feature registers its rules,
	/// which PUBLISHES its tags (<c>key@version</c>): only features whose lock-step part is identical to the original mod are installed here
	/// (LobbyRules 1.0.0, BuildingLimits 1.0.1, Tweaks 1.0.1 anonymous attacks + next host, Cheats 1.0.0 meteor rules, Fixes 1.0.0).
	/// Order = the order of the first rule of each mod in <c>modcore.mods</c> (readers only build a set, so the order is cosmetic).
	/// </summary>
	internal static class BuiltInFeatures
	{
		private static bool installed;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Install()
		{
			if (installed) return;
			installed = true;
			Run(LobbyRulesFeature.Install, "LobbyRules");
			// Upkeep 1.0.3, Casino 1.0.2 (before BuildingLimits: its suggested limit 1 for limits.24), Revive 1.0.1
			Run(UpkeepFeature.Install, "Upkeep");
			Run(CasinoFeature.Install, "Casino");
			Run(ReviveFeature.Install, "Revive");
			Run(JapanFeature.Install, "CivJapan");
			// EuropeReskin 1.0.0: looks only (its own switch; publishes nothing). Its prefabs are in ModSkins (editor import).
			Run(ModFeatures.EuropeReskin.MarkAvailable, "EuropeReskin");
			Run(BuildingLimitsFeature.Install, "BuildingLimits");
			// Technology limits 1.0.0: per-island limits through ModBuildingLimits' island sources
			Run(TechLimitsFeature.Install, "TechLimits");
			Run(TweaksFeature.Install, "Tweaks");
			Run(CheatsMeteor.Install, "Cheats meteor rules");
			Run(FixesFeature.Install, "Fixes");
			// Speed-up (its own tags)
			Run(SpeedUpFeature.Install, "Speed-up");
		}

		private static void Run(Action install, string what)
		{
			try { install(); }
			catch (Exception e) { Debug.LogError("[Mods] built-in feature " + what + " failed to install: " + e); }
		}
	}
}
