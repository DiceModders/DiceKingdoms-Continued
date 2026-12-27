using System.Collections.Generic;
using Tayx.Graphy.UI;
using Tayx.Graphy.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Fps
{
	// FPS module: position in its corner and the visibility of graph, texts and backgrounds per module state.
	public class G_FpsManager : MonoBehaviour, IMovable, IModifiableState
	{
		[SerializeField]
		private GameObject m_fpsGraphGameObject;

		[SerializeField]
		private List<GameObject> m_nonBasicTextGameObjects = new List<GameObject>();

		[SerializeField]
		private List<Image> m_backgroundImages = new List<Image>();

		private GraphyManager m_graphyManager;

		private G_FpsGraph m_fpsGraph;

		private G_FpsMonitor m_fpsMonitor;

		private G_FpsText m_fpsText;

		private RectTransform m_rectTransform;

		private Vector2 m_origPosition = Vector2.zero;

		private List<GameObject> m_childrenGameObjects = new List<GameObject>();

		private GraphyManager.ModuleState m_previousModuleState;

		private GraphyManager.ModuleState m_currentModuleState;

		private void Awake()
		{
			Init();
		}

		private void Start()
		{
			UpdateParameters();
		}

		public void SetPosition(GraphyManager.ModulePosition newModulePosition, Vector2 offset)
		{
			G_ModulePosition.Apply(m_rectTransform, m_origPosition, newModulePosition, offset);
		}

		public void SetState(GraphyManager.ModuleState state, bool silentUpdate = false)
		{
			if (!silentUpdate)
			{
				m_previousModuleState = m_currentModuleState;
			}
			m_currentModuleState = state;
			switch (state)
			{
				case GraphyManager.ModuleState.FULL:
					gameObject.SetActive(true);
					m_childrenGameObjects.SetAllActive(true);
					SetGraphActive(true);
					SetBackground(0);
					break;
				case GraphyManager.ModuleState.TEXT:
					gameObject.SetActive(true);
					m_childrenGameObjects.SetAllActive(true);
					SetGraphActive(false);
					SetBackground(1);
					break;
				case GraphyManager.ModuleState.BASIC:
					gameObject.SetActive(true);
					m_childrenGameObjects.SetAllActive(true);
					m_nonBasicTextGameObjects.SetAllActive(false);
					SetGraphActive(false);
					SetBackground(2);
					break;
				case GraphyManager.ModuleState.BACKGROUND:
					gameObject.SetActive(true);
					m_childrenGameObjects.SetAllActive(false);
					SetGraphActive(false);
					m_backgroundImages.SetAllActive(false);
					break;
				case GraphyManager.ModuleState.OFF:
					gameObject.SetActive(false);
					break;
			}
		}

		private void SetBackground(int index)
		{
			if (m_graphyManager.Background)
			{
				m_backgroundImages.SetOneActive(index);
			}
			else
			{
				m_backgroundImages.SetAllActive(false);
			}
		}

		public void RestorePreviousState()
		{
			SetState(m_previousModuleState);
		}

		public void UpdateParameters()
		{
			SetColors();
			m_fpsGraph.UpdateParameters();
			m_fpsMonitor.UpdateParameters();
			m_fpsText.UpdateParameters();
			SetState(m_graphyManager.FpsModuleState);
		}

		public void RefreshParameters()
		{
			SetColors();
			m_fpsGraph.UpdateParameters();
			m_fpsMonitor.UpdateParameters();
			m_fpsText.UpdateParameters();
			SetState(m_currentModuleState, true);
		}

		private void SetColors()
		{
			for (int i = 0; i < m_backgroundImages.Count; i++)
			{
				m_backgroundImages[i].color = m_graphyManager.BackgroundColor;
			}
		}

		private void Init()
		{
			m_graphyManager = transform.root.GetComponentInChildren<GraphyManager>();
			m_rectTransform = GetComponent<RectTransform>();
			m_origPosition = m_rectTransform.anchoredPosition;
			m_fpsGraph = GetComponent<G_FpsGraph>();
			m_fpsMonitor = GetComponent<G_FpsMonitor>();
			m_fpsText = GetComponent<G_FpsText>();
			foreach (Transform child in transform)
			{
				if (child.parent == transform)
				{
					m_childrenGameObjects.Add(child.gameObject);
				}
			}
		}

		private void SetGraphActive(bool active)
		{
			m_fpsGraph.enabled = active;
			m_fpsGraphGameObject.SetActive(active);
		}
	}
}
