using Tayx.Graphy.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Ram
{
	// Allocated / reserved / mono memory history graphs, scaled to the highest reserved value.
	public class G_RamGraph : G_Graph
	{
		[SerializeField]
		private Image m_imageAllocated;

		[SerializeField]
		private Image m_imageReserved;

		[SerializeField]
		private Image m_imageMono;

		[SerializeField]
		private Shader ShaderFull;

		[SerializeField]
		private Shader ShaderLight;

		[SerializeField]
		private bool m_isInitialized;

		private GraphyManager m_graphyManager;

		private G_RamMonitor m_ramMonitor;

		private int m_resolution = 150;

		private G_GraphShader m_shaderGraphAllocated;

		private G_GraphShader m_shaderGraphReserved;

		private G_GraphShader m_shaderGraphMono;

		private float[] m_allocatedArray;

		private float[] m_reservedArray;

		private float[] m_monoArray;

		private float m_highestMemory;

		private void Update()
		{
			UpdateGraph();
		}

		public void UpdateParameters()
		{
			if (m_shaderGraphAllocated == null || m_shaderGraphReserved == null || m_shaderGraphMono == null)
			{
				return;
			}
			switch (m_graphyManager.GraphyMode)
			{
				case GraphyManager.Mode.FULL:
					SetShader(m_shaderGraphAllocated, G_GraphShader.ArrayMaxSizeFull, ShaderFull);
					SetShader(m_shaderGraphReserved, G_GraphShader.ArrayMaxSizeFull, ShaderFull);
					SetShader(m_shaderGraphMono, G_GraphShader.ArrayMaxSizeFull, ShaderFull);
					break;
				case GraphyManager.Mode.LIGHT:
					SetShader(m_shaderGraphAllocated, G_GraphShader.ArrayMaxSizeLight, ShaderLight);
					SetShader(m_shaderGraphReserved, G_GraphShader.ArrayMaxSizeLight, ShaderLight);
					SetShader(m_shaderGraphMono, G_GraphShader.ArrayMaxSizeLight, ShaderLight);
					break;
			}
			m_shaderGraphAllocated.InitializeShader();
			m_shaderGraphReserved.InitializeShader();
			m_shaderGraphMono.InitializeShader();
			// The shader's array is fixed (LIGHT 128 / FULL 512); the original prefab has 150 in LIGHT mode.
			m_resolution = Mathf.Min(m_graphyManager.RamGraphResolution, m_shaderGraphAllocated.ArrayMaxSize);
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
			float allocatedMemory = m_ramMonitor.AllocatedRam;
			float reservedMemory = m_ramMonitor.ReservedRam;
			float monoMemory = m_ramMonitor.MonoRam;
			m_highestMemory = 0f;
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				if (i >= m_resolution - 1)
				{
					m_allocatedArray[i] = allocatedMemory;
					m_reservedArray[i] = reservedMemory;
					m_monoArray[i] = monoMemory;
				}
				else
				{
					m_allocatedArray[i] = m_allocatedArray[i + 1];
					m_reservedArray[i] = m_reservedArray[i + 1];
					m_monoArray[i] = m_monoArray[i + 1];
				}
				if (m_highestMemory < m_reservedArray[i])
				{
					m_highestMemory = m_reservedArray[i];
				}
			}
			for (int i = 0; i <= m_resolution - 1; i++)
			{
				m_shaderGraphAllocated.ShaderArrayValues[i] = m_allocatedArray[i] / m_highestMemory;
				m_shaderGraphReserved.ShaderArrayValues[i] = m_reservedArray[i] / m_highestMemory;
				m_shaderGraphMono.ShaderArrayValues[i] = m_monoArray[i] / m_highestMemory;
			}
			m_shaderGraphAllocated.UpdatePoints();
			m_shaderGraphReserved.UpdatePoints();
			m_shaderGraphMono.UpdatePoints();
		}

		protected override void CreatePoints()
		{
			if (m_shaderGraphAllocated.ShaderArrayValues == null || m_allocatedArray.Length != m_resolution)
			{
				m_allocatedArray = new float[m_resolution];
				m_reservedArray = new float[m_resolution];
				m_monoArray = new float[m_resolution];
				m_shaderGraphAllocated.ShaderArrayValues = new float[m_resolution];
				m_shaderGraphReserved.ShaderArrayValues = new float[m_resolution];
				m_shaderGraphMono.ShaderArrayValues = new float[m_resolution];
			}
			for (int i = 0; i < m_resolution; i++)
			{
				m_shaderGraphAllocated.ShaderArrayValues[i] = 0f;
				m_shaderGraphReserved.ShaderArrayValues[i] = 0f;
				m_shaderGraphMono.ShaderArrayValues[i] = 0f;
			}
			// Each graph is drawn in its single colour (the three shader colours equal).
			SetColor(m_shaderGraphAllocated, m_graphyManager.AllocatedRamColor);
			SetColor(m_shaderGraphReserved, m_graphyManager.ReservedRamColor);
			SetColor(m_shaderGraphMono, m_graphyManager.MonoRamColor);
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
			m_ramMonitor = GetComponent<G_RamMonitor>();
			m_shaderGraphAllocated = new G_GraphShader { Image = m_imageAllocated };
			m_shaderGraphReserved = new G_GraphShader { Image = m_imageReserved };
			m_shaderGraphMono = new G_GraphShader { Image = m_imageMono };
			UpdateParameters();
			m_isInitialized = true;
		}
	}
}
