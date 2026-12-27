using System;
using UnityEngine;

namespace Tayx.Graphy.Fps
{
	// Current, average (last 1024 frames), 1% and 0.1% low fps.
	public class G_FpsMonitor : MonoBehaviour
	{
		private short[] m_fpsSamples;

		private short[] m_fpsSamplesSorted;

		private short m_fpsSamplesCapacity = 1024;

		private short m_onePercentSamples = 10;

		private short m_zero1PercentSamples = 1;

		private short m_fpsSamplesCount;

		private short m_indexSample;

		private float m_unscaledDeltaTime;

		public short CurrentFPS { get; private set; }

		public short AverageFPS { get; private set; }

		public short OnePercentFPS { get; private set; }

		public short Zero1PercentFps { get; private set; }

		private void Awake()
		{
			Init();
		}

		private void Update()
		{
			m_unscaledDeltaTime = Time.unscaledDeltaTime;
			CurrentFPS = (short)Mathf.RoundToInt(1f / m_unscaledDeltaTime);
			uint averageAddedFps = 0u;
			m_indexSample++;
			if (m_indexSample >= m_fpsSamplesCapacity)
			{
				m_indexSample = 0;
			}
			m_fpsSamples[m_indexSample] = CurrentFPS;
			if (m_fpsSamplesCount < m_fpsSamplesCapacity)
			{
				m_fpsSamplesCount++;
			}
			for (int i = 0; i < m_fpsSamplesCount; i++)
			{
				averageAddedFps += (uint)m_fpsSamples[i];
			}
			AverageFPS = (short)((float)averageAddedFps / (float)m_fpsSamplesCount);
			// Rebuild: default short ordering instead of a comparison delegate (same order).
			m_fpsSamples.CopyTo(m_fpsSamplesSorted, 0);
			Array.Sort(m_fpsSamplesSorted);
			bool zero1PercentCalculated = false;
			uint totalAddedFps = 0u;
			short samplesToIterateThroughForOnePercent = m_fpsSamplesCount < m_onePercentSamples ? m_fpsSamplesCount : m_onePercentSamples;
			short samplesToIterateThroughForZero1Percent = m_fpsSamplesCount < m_zero1PercentSamples ? m_fpsSamplesCount : m_zero1PercentSamples;
			short sampleToStartIn = (short)(m_fpsSamplesCapacity - m_fpsSamplesCount);
			for (short i = sampleToStartIn; i < sampleToStartIn + samplesToIterateThroughForOnePercent; i++)
			{
				totalAddedFps += (ushort)m_fpsSamplesSorted[i];
				if (!zero1PercentCalculated && i >= samplesToIterateThroughForZero1Percent - 1)
				{
					zero1PercentCalculated = true;
					Zero1PercentFps = (short)((float)totalAddedFps / (float)m_zero1PercentSamples);
				}
			}
			OnePercentFPS = (short)((float)totalAddedFps / (float)m_onePercentSamples);
		}

		public void UpdateParameters()
		{
			m_onePercentSamples = (short)(m_fpsSamplesCapacity / 100);
			m_zero1PercentSamples = (short)(m_fpsSamplesCapacity / 1000);
		}

		private void Init()
		{
			m_fpsSamples = new short[m_fpsSamplesCapacity];
			m_fpsSamplesSorted = new short[m_fpsSamplesCapacity];
			UpdateParameters();
		}
	}
}
