using UnityEngine;

namespace Tayx.Graphy.Utils.NumString
{
	// Cached one-decimal float strings (no allocation for the values in the buffers).
	public static class G_FloatString
	{
		private const string m_floatFormat = "0.0";

		private static float m_decimalMultiplier = 10f;

		private static string[] m_negativeBuffer = new string[0];

		private static string[] m_positiveBuffer = new string[0];

		public static float MinValue => -(m_negativeBuffer.Length - 1).FromIndex();

		public static float MaxValue => (m_positiveBuffer.Length - 1).FromIndex();

		public static void Init(float minNegativeValue, float maxPositiveValue)
		{
			if (MinValue > minNegativeValue && minNegativeValue <= 0f)
			{
				int length = Mathf.Abs(minNegativeValue.ToIndex());
				m_negativeBuffer = new string[length];
				for (int i = 0; i < length; i++)
				{
					m_negativeBuffer[i] = (-i - 1).FromIndex().ToString(m_floatFormat);
				}
			}
			if (MaxValue < maxPositiveValue && maxPositiveValue >= 0f)
			{
				int length = maxPositiveValue.ToIndex() + 1;
				m_positiveBuffer = new string[length];
				for (int i = 0; i < length; i++)
				{
					m_positiveBuffer[i] = i.FromIndex().ToString(m_floatFormat);
				}
			}
		}

		public static void Dispose()
		{
			m_negativeBuffer = new string[0];
			m_positiveBuffer = new string[0];
		}

		public static string ToStringNonAlloc(this float value)
		{
			int index = value.ToIndex();
			if (value < 0f && index < m_negativeBuffer.Length)
			{
				return m_negativeBuffer[index];
			}
			if (value >= 0f && index < m_positiveBuffer.Length)
			{
				return m_positiveBuffer[index];
			}
			return value.ToString();
		}

		public static string ToStringNonAlloc(this float value, string format)
		{
			int index = value.ToIndex();
			if (value < 0f && index < m_negativeBuffer.Length)
			{
				return m_negativeBuffer[index];
			}
			if (value >= 0f && index < m_positiveBuffer.Length)
			{
				return m_positiveBuffer[index];
			}
			return value.ToString(format);
		}

		public static int ToInt(this float f)
		{
			return (int)f;
		}

		public static float ToFloat(this int i)
		{
			return i;
		}

		private static int ToIndex(this float f)
		{
			return Mathf.Abs((f * m_decimalMultiplier).ToInt());
		}

		private static float FromIndex(this int i)
		{
			return i.ToFloat() / m_decimalMultiplier;
		}
	}
}
