using UnityEngine;

namespace DiceKingdoms.Meta
{
	public abstract class AbstractSettingInterface : MonoBehaviour
	{
		public abstract bool Interactable { set; }

		public abstract void BindSetting(SettingSet.ISetting setting);
	}
}
