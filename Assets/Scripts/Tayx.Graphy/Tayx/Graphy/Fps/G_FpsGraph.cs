using Tayx.Graphy.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Fps
{
	// FPS history graph (shader driven), scaled to the highest recent value.
	public class G_FpsGraph : G_Graph
	{
		[SerializeField]
		private Image m_imageGraph;

		[SerializeField]
		private Shader ShaderFull;

		[SerializeField]
		private Shader ShaderLight;

		[SerializeField]
		private bool m_isInitialized;

		private GraphyManager m_graphyManager;

		private G_FpsMonitor m_fpsMonitor;

		private int m_resolution = 150;

		private G_GraphShader m_shaderGraph;

		private int[] m_fpsArray;

		private int m_highestFps;

		private void Update()
		{
			UpdateGraph();
		}

		public void UpdateParameters()
		{
			if (m_shaderGraph == null)
			{
				return;
			}
			switch (m_graphyManager.GraphyMode)
			{
				case GraphyManager.Mode.FULL:
					m_shaderGraph.ArrayMaxSize = G_GraphShader.ArrayMaxSizeFull;
					m_shaderGraph.Image.material = new Material(ShaderFull);
					break;
				case GraphyManager.Mode.LIGHT:
					m_shaderGraph.ArrayMaxSize = G_GraphShader.ArrayMaxSizeLight;
					m_shaderGraph.Image.material = new Material(ShaderLight);
					break;
			}
			m_shaderGraph.InitializeShader();
			m_resolution = Mathf.Min(m_graphyManager.FpsGraphResolution, m_shaderGraph.ArrayMaxSize);
			CreatePoints();
		}

		protected override void UpdateGraph()
		{
			if (!m_isInitialized)
			{
				Init();
			}
			short fps = (short)(1f / Time.unscaledDeltaTime);
			int currentMaxFps = 0;
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				if (i >= m_resolution - 1)
				{
					m_fpsArray[i] = fps;
				}
				else
				{
					m_fpsArray[i] = m_fpsArray[i + 1];
				}
				if (currentMaxFps < m_fpsArray[i])
				{
					currentMaxFps = m_fpsArray[i];
				}
			}
			m_highestFps = m_highestFps < 1 || m_highestFps <= currentMaxFps ? currentMaxFps : m_highestFps - 1;
			m_highestFps = m_highestFps > 0 ? m_highestFps : 1;
			if (m_shaderGraph.ShaderArrayValues == null)
			{
				m_fpsArray = new int[m_resolution];
				m_shaderGraph.ShaderArrayValues = new float[m_resolution];
			}
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				m_shaderGraph.ShaderArrayValues[i] = m_fpsArray[i] / (float)m_highestFps;
			}
			m_shaderGraph.UpdatePoints();
			// Integer division as in Graphy.
			m_shaderGraph.Average = m_fpsMonitor.AverageFPS / m_highestFps;
			m_shaderGraph.UpdateAverage();
			m_shaderGraph.GoodThreshold = (float)m_graphyManager.GoodFPSThreshold / m_highestFps;
			m_shaderGraph.CautionThreshold = (float)m_graphyManager.CautionFPSThreshold / m_highestFps;
			m_shaderGraph.UpdateThresholds();
		}

		protected override void CreatePoints()
		{
			if (m_shaderGraph.ShaderArrayValues == null || m_fpsArray.Length != m_resolution)
			{
				m_fpsArray = new int[m_resolution];
				m_shaderGraph.ShaderArrayValues = new float[m_resolution];
			}
			for (int i = 0; i < m_resolution; i++)
			{
				m_shaderGraph.ShaderArrayValues[i] = 0f;
			}
			m_shaderGraph.GoodColor = m_graphyManager.GoodFPSColor;
			m_shaderGraph.CautionColor = m_graphyManager.CautionFPSColor;
			m_shaderGraph.CriticalColor = m_graphyManager.CriticalFPSColor;
			m_shaderGraph.UpdateColors();
			m_shaderGraph.UpdateArray();
		}

		private void Init()
		{
			m_graphyManager = transform.root.GetComponentInChildren<GraphyManager>();
			m_fpsMonitor = GetComponent<G_FpsMonitor>();
			m_shaderGraph = new G_GraphShader
			{
				Image = m_imageGraph
			};
			UpdateParameters();
			m_isInitialized = true;
		}
	}
}
