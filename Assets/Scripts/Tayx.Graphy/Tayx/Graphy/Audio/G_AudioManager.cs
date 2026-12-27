using System.Collections.Generic;
using Tayx.Graphy.UI;
using Tayx.Graphy.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Tayx.Graphy.Audio
{
	// Audio module: position and the visibility of graph, text and backgrounds per module state.
	public class G_AudioManager : MonoBehaviour, IMovable, IModifiableState
	{
		[SerializeField]
		private GameObject m_audioGraphGameObject;

		[SerializeField]
		private Text m_audioDbText;

		[SerializeField]
		private List<Image> m_backgroundImages = new List<Image>();

		private GraphyManager m_graphyManager;

		private G_AudioGraph m_audioGraph;

		private G_AudioMonitor m_audioMonitor;

		private G_AudioText m_audioText;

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
				case GraphyManager.ModuleState.BASIC:
					gameObject.SetActive(true);
					m_childrenGameObjects.SetAllActive(true);
					SetGraphActive(false);
					SetBackground(1);
					break;
				case GraphyManager.ModuleState.BACKGROUND:
					gameObject.SetActive(true);
					SetGraphActive(false);
					m_childrenGameObjects.SetAllActive(false);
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
			m_audioGraph.UpdateParameters();
			m_audioMonitor.UpdateParameters();
			m_audioText.UpdateParameters();
			SetState(m_graphyManager.AudioModuleState);
		}

		public void RefreshParameters()
		{
			SetColors();
			m_audioGraph.UpdateParameters();
			m_audioMonitor.UpdateParameters();
			m_audioText.UpdateParameters();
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
			m_audioGraph = GetComponent<G_AudioGraph>();
			m_audioMonitor = GetComponent<G_AudioMonitor>();
			m_audioText = GetComponent<G_AudioText>();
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
			m_audioGraph.enabled = active;
			m_audioGraphGameObject.SetActive(active);
		}
	}
}
