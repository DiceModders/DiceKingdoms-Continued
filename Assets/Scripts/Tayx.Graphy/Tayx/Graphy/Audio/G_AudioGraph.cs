using Tayx.Graphy.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Audio
{
	// Spectrum bars (groups of three samples, the third left empty) and their decaying peaks.
	public class G_AudioGraph : G_Graph
	{
		[SerializeField]
		private Image m_imageGraph;

		[SerializeField]
		private Image m_imageGraphHighestValues;

		[SerializeField]
		private Shader ShaderFull;

		[SerializeField]
		private Shader ShaderLight;

		[SerializeField]
		private bool m_isInitialized;

		private GraphyManager m_graphyManager;

		private G_AudioMonitor m_audioMonitor;

		private int m_resolution = 40;

		private G_GraphShader m_shaderGraph;

		private G_GraphShader m_shaderGraphHighestValues;

		private float[] m_graphArray;

		private float[] m_graphArrayHighestValue;

		private void OnEnable()
		{
			m_audioMonitor = GetComponent<G_AudioMonitor>();
		}

		private void Update()
		{
			if (m_audioMonitor.SpectrumDataAvailable)
			{
				UpdateGraph();
			}
		}

		public void UpdateParameters()
		{
			if (m_shaderGraph == null || m_shaderGraphHighestValues == null)
			{
				return;
			}
			switch (m_graphyManager.GraphyMode)
			{
				case GraphyManager.Mode.FULL:
					SetShader(m_shaderGraph, G_GraphShader.ArrayMaxSizeFull, ShaderFull);
					SetShader(m_shaderGraphHighestValues, G_GraphShader.ArrayMaxSizeFull, ShaderFull);
					break;
				case GraphyManager.Mode.LIGHT:
					SetShader(m_shaderGraph, G_GraphShader.ArrayMaxSizeLight, ShaderLight);
					SetShader(m_shaderGraphHighestValues, G_GraphShader.ArrayMaxSizeLight, ShaderLight);
					break;
			}
			m_shaderGraph.InitializeShader();
			m_shaderGraphHighestValues.InitializeShader();
			m_resolution = Mathf.Min(m_graphyManager.AudioGraphResolution, m_shaderGraph.ArrayMaxSize);
			CreatePoints();
		}

		private static void SetShader(G_GraphShader graph, int arrayMaxSize, Shader shader)
		{
			graph.ArrayMaxSize = arrayMaxSize;
			graph.Image.material = new Material(shader);
		}

		protected override void UpdateGraph()
		{
			if (!m_isInitialized)
			{
				Init();
			}
			int incrementPerIteration = Mathf.FloorToInt(m_audioMonitor.Spectrum.Length / (float)m_resolution);
			FillBars(m_audioMonitor.Spectrum, m_graphArray, incrementPerIteration);
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				m_shaderGraph.ShaderArrayValues[i] = m_graphArray[i];
			}
			m_shaderGraph.UpdatePoints();
			FillBars(m_audioMonitor.SpectrumHighestValues, m_graphArrayHighestValue, incrementPerIteration);
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				m_shaderGraphHighestValues.ShaderArrayValues[i] = m_graphArrayHighestValue[i];
			}
			m_shaderGraphHighestValues.UpdatePoints();
		}

		// Every third bar averages the group of three, the first of the group stays empty (-1) as a gap.
		private void FillBars(float[] spectrum, float[] bars, int incrementPerIteration)
		{
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				float currentValue = 0f;
				for (int j = 0; j < incrementPerIteration; j++)
				{
					currentValue += spectrum[i * incrementPerIteration + j];
				}
				float normalized = m_audioMonitor.dBNormalized(m_audioMonitor.lin2dB(currentValue / incrementPerIteration));
				if ((i + 1) % 3 == 0 && i > 1)
				{
					float value = (normalized + bars[i - 1] + bars[i - 2]) / 3f;
					bars[i] = value;
					bars[i - 1] = value;
					bars[i - 2] = -1f;
				}
				else
				{
					bars[i] = normalized;
				}
			}
		}

		protected override void CreatePoints()
		{
			if (m_shaderGraph.ShaderArrayValues == null || m_shaderGraph.ShaderArrayValues.Length != m_resolution)
			{
				m_graphArray = new float[m_resolution];
				m_graphArrayHighestValue = new float[m_resolution];
				m_shaderGraph.ShaderArrayValues = new float[m_resolution];
				m_shaderGraphHighestValues.ShaderArrayValues = new float[m_resolution];
			}
			for (int i = 0; i < m_resolution; i++)
			{
				m_shaderGraph.ShaderArrayValues[i] = 0f;
				m_shaderGraphHighestValues.ShaderArrayValues[i] = 0f;
			}
			SetColor(m_shaderGraph, m_graphyManager.AudioGraphColor);
			SetColor(m_shaderGraphHighestValues, m_graphyManager.AudioGraphColor);
		}

		private static void SetColor(G_GraphShader graph, Color color)
		{
			graph.GoodColor = color;
			graph.CautionColor = color;
			graph.CriticalColor = color;
			graph.UpdateColors();
			graph.GoodThreshold = 0f;
			graph.CautionThreshold = 0f;
			graph.UpdateThresholds();
			graph.UpdateArray();
			graph.Average = 0f;
			graph.UpdateAverage();
		}

		private void Init()
		{
			m_graphyManager = transform.root.GetComponentInChildren<GraphyManager>();
			m_audioMonitor = GetComponent<G_AudioMonitor>();
			m_shaderGraph = new G_GraphShader { Image = m_imageGraph };
			m_shaderGraphHighestValues = new G_GraphShader { Image = m_imageGraphHighestValues };
			UpdateParameters();
			m_isInitialized = true;
		}
	}
}
