using System;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Widget bound to one <see cref="SettingSet.Setting{T}"/>: shows the current value and follows
	/// <see cref="SettingSet.Setting{T}.OnValueChanged"/>; user edits go through <c>setting.Value</c>
	/// (so set-level OnChange, and for lobby settings the network send, fire as usual).
	/// </summary>
	public abstract class SettingInterface<T> : AbstractSettingInterface
	{
		protected SettingSet.Setting<T> setting;

		private Action<T> onValueChanged;

		public override void BindSetting(SettingSet.ISetting setting)
		{
			onValueChanged ??= SetValue;
			if (this.setting != null)
				this.setting.OnValueChanged -= onValueChanged;
			this.setting = (SettingSet.Setting<T>)setting;
			SetValue(this.setting.Value);
			this.setting.OnValueChanged += onValueChanged;
		}

		protected void OnDestroy()
		{
			if (setting != null && onValueChanged != null)
				setting.OnValueChanged -= onValueChanged;
		}

		protected abstract void SetValue(T value);
	}
}
