using System;
using DiceKingdoms.Game;
using UnityEngine;

namespace DiceKingdoms.Mods
{
	/// <summary>
	/// ModCore <c>BuildActions</c> (<c>ModCore\Building\BuildActions.cs</c>): a mod's own build action travels as the game's
	/// REPAIR_BUILDING action on a building id with a marker: bit 30 plus the code in bits 24..29 (<c>id | 0x40000000 | code &lt;&lt; 24</c>).
	/// Real ids are <c>y &lt;&lt; 16 | x</c> with x, y below 256, so those bits are free. The game plans it like any action (preview on the
	/// planner's screen, PlanActionRPC / PlanActionClientRPC, host applies it in BuildPhase.ApplyChanges for islands it does not preview); the
	/// rebuild owns BuildData.DoAction, so it asks <see cref="TryRun"/> first (ModCore needed a native detour). An unknown code fails the action
	/// (dropped), as ModCore. Codes: 0 Upkeep (Cathedral offering), 1 Casino (spin).
	/// </summary>
	public static class ModBuildActions
	{
		/// <summary>Runs the action on one island (<paramref name="data"/>.Island); returns true when it happened. Same checks on every computer.</summary>
		public delegate bool Handler(BuildData data, int buildingId);

		public const int Marker = 0x40000000, CodeShift = 24, MaxCode = 63, IdMask = 0x00FFFFFF;

		public const int UpkeepOffering = 0, CasinoSpin = 1;

		private static readonly Handler[] handlers = new Handler[MaxCode + 1];
		private static readonly string[] owners = new string[MaxCode + 1];

		public static bool Register(int code, string owner, Handler handler)
		{
			if (code < 0 || code > MaxCode || handler == null)
			{
				Debug.LogError("[Mods] build actions: code " + code + " (" + owner + ") is not 0.." + MaxCode);
				return false;
			}
			if (handlers[code] != null)
			{
				Debug.LogError("[Mods] build actions: code " + code + " is already used by " + owners[code] + "; " + owner + " was refused");
				return false;
			}
			handlers[code] = handler;
			owners[code] = owner ?? "?";
			return true;
		}

		/// <summary>Plans the action on <paramref name="buildingId"/> for the island of <paramref name="data"/> (the local player's). False when refused.</summary>
		public static bool Plan(BuildData data, int code, int buildingId)
		{
			if (data == null || code < 0 || code > MaxCode || handlers[code] == null || (buildingId & ~IdMask) != 0) return false;
			return data.RepairBuilding(new Building.Id(buildingId | Marker | (code << CodeShift)));
		}

		/// <summary>True when <paramref name="id"/> carries the mod marker (the action is a mod action, never a repair).</summary>
		public static bool IsModAction(Building.Id id) => (id.value & Marker) != 0;

		/// <summary>
		/// Called first in BuildData.DoAction for REPAIR_BUILDING. Returns false when it is a normal repair (the game handles it); true when it was a
		/// mod action, with <paramref name="result"/> = the handler's answer (unknown code: false = dropped).
		/// </summary>
		public static bool TryRun(BuildData data, Building.Id id, out bool result)
		{
			result = false;
			int value = id.value;
			if ((value & Marker) == 0) return false;
			Handler handler = handlers[(value >> CodeShift) & MaxCode];
			if (handler == null) return true;
			try { result = handler(data, value & IdMask); }
			catch (Exception e)
			{
				Debug.LogError("[Mods] build actions: a mod action failed: " + e);
				result = false;
			}
			return true;
		}
	}
}
