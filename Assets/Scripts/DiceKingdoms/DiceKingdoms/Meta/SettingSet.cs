using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using JetBrains.Annotations;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	// Network/disk format is JsonUtility JSON (UTF-8) of the whole set.
	[Serializable]
	public abstract class SettingSet
	{
		public interface ISetting
		{
			bool Initialized { get; }

			bool IsDefault { get; }

			event Action OnChange;

			void InitDefault();

			void InitImport(ISetting that);

			void CopyFrom(ISetting that);
		}

		[Serializable]
		public class Setting<T> : ISetting
		{
			[SerializeField]
			private T defaultValue;

			[HideInInspector]
			[SerializeField]
			private T value;

			protected Action<T> apply;

			[HideInInspector]
			[SerializeField]
			private bool initialized;

			public T DefaultValue => defaultValue;

			public T Value
			{
				get => value;
				set
				{
					if (EqualityComparer<T>.Default.Equals(value, this.value))
						return;
					this.value = value;
					Apply();
				}
			}

			public Range<T>? Range { get; set; }

			public bool Initialized => initialized;

			public bool IsDefault => EqualityComparer<T>.Default.Equals(Value, DefaultValue);

			public event Action<T> OnValueChanged;

			public event Action OnChange;

			public Setting(Action<T> apply = null)
			{
				this.apply = apply;
			}

			// Rebuild: settings made in code (built-in mod switches) give their default here instead of in a scene.
			public Setting(T defaultValue, Action<T> apply = null)
			{
				this.defaultValue = defaultValue;
				this.apply = apply;
			}

			public void InitDefault()
			{
				initialized = true;
				value = DefaultValue;
				Apply();
			}

			// Takes the imported value as is (no equality check), unlike CopyFrom.
			public void InitImport(ISetting that)
			{
				initialized = true;
				value = ((Setting<T>)that).value;
				Apply();
			}

			public void CopyFrom(ISetting that)
			{
				Value = ((Setting<T>)that).value;
			}

			private void Apply()
			{
				apply?.Invoke(value);
				OnValueChanged?.Invoke(value);
				OnChange?.Invoke();
			}

			public override string ToString()
			{
				return string.Format("{0} (default: {1})", value, defaultValue);
			}
		}

		public readonly struct ReflectedSetting<TSetting> where TSetting : ISetting
		{
			private readonly FieldInfo fieldInfo;

			[CanBeNull]
			public string HeaderKey => fieldInfo.GetCustomAttribute<HeaderAttribute>()?.header;

			public string DisplayNameKey => fieldInfo.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? fieldInfo.Name;

			// T of the first Setting<T> in the field type's base chain.
			[CanBeNull]
			public Type ValueType
			{
				get
				{
					for (Type type = fieldInfo.FieldType; type != null; type = type.BaseType)
					{
						if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Setting<>))
							return type.GetGenericArguments()[0];
					}
					return null;
				}
			}

			public TSetting Get(SettingSet set)
			{
				return (TSetting)fieldInfo.GetValue(set);
			}

			public ReflectedSetting(FieldInfo fieldInfo)
			{
				this.fieldInfo = fieldInfo;
			}
		}

		public readonly struct Range<T>
		{
			public T Min { get; }

			public T Max { get; }

			public Range(T min, T max)
			{
				Min = min;
				Max = max;
			}
		}

		// Public instance fields per concrete type (reflection result cached).
		private static readonly Dictionary<Type, FieldInfo[]> fieldsByType = new Dictionary<Type, FieldInfo[]>();

		[Header("Meta")]
		public string name;

		public bool remote;

		[NonSerialized]
		private Action onSettingChange;

		public bool IsDefault
		{
			get
			{
				foreach (FieldInfo field in Fields)
				{
					if (field.GetValue(this) is ISetting setting && !setting.IsDefault)
						return false;
				}
				return true;
			}
		}

		public event Action OnChange;

		private FieldInfo[] Fields
		{
			get
			{
				Type type = GetType();
				if (!fieldsByType.TryGetValue(type, out FieldInfo[] fields))
				{
					fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
					fieldsByType.Add(type, fields);
				}
				return fields;
			}
		}

		public void InitDefault()
		{
			foreach (FieldInfo field in Fields)
			{
				if (field.GetValue(this) is ISetting setting)
					setting.InitDefault();
			}
			InitCommon();
		}

		public byte[] Export()
		{
			return Encoding.UTF8.GetBytes(JsonUtility.ToJson(this));
		}

		// Plain JSON load: settings are NOT re-initialized (no InitImport).
		public static T Import<T>(byte[] bytes) where T : SettingSet
		{
			return (T)JsonUtility.FromJson(Encoding.UTF8.GetString(bytes), typeof(T));
		}

		// Settings the source never initialized fall back to their defaults.
		public void InitImport(byte[] bytes)
		{
			SettingSet that = (SettingSet)JsonUtility.FromJson(Encoding.UTF8.GetString(bytes), GetType());
			foreach (FieldInfo field in Fields)
			{
				if (field.GetValue(this) is not ISetting setting)
					continue;
				ISetting imported = (ISetting)field.GetValue(that);
				if (imported.Initialized)
					setting.InitImport(imported);
				else
					setting.InitDefault();
			}
			InitCommon();
		}

		// Subscribes again on every call (handlers stack up), same as the original.
		private void InitCommon()
		{
			onSettingChange ??= RaiseOnChange;
			foreach (FieldInfo field in Fields)
			{
				if (field.GetValue(this) is ISetting setting)
					setting.OnChange += onSettingChange;
			}
			OnChange?.Invoke();
		}

		private void RaiseOnChange()
		{
			OnChange?.Invoke();
		}

		public void CopyFrom(SettingSet that)
		{
			foreach (FieldInfo field in Fields)
			{
				if (field.GetValue(this) is ISetting setting)
					setting.CopyFrom((ISetting)field.GetValue(that));
			}
		}

		public IEnumerable<ReflectedSetting<TSetting>> ReflectSettings<TSetting>() where TSetting : ISetting
		{
			foreach (FieldInfo field in Fields)
			{
				if (field.GetValue(this) is TSetting)
					yield return new ReflectedSetting<TSetting>(field);
			}
		}
	}
}
