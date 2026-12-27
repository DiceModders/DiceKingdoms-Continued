using System.Collections.Generic;
using System.Text;
using Tayx.Graphy.UI;
using Tayx.Graphy.Utils;
using Tayx.Graphy.Utils.NumString;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace Tayx.Graphy.Advanced
{
	// System information panel: CPU, RAM, GPU, VRAM, screen, window and VR resolution, OS.
	public class G_AdvancedData : MonoBehaviour, IMovable, IModifiableState
	{
		[SerializeField]
		private List<Image> m_backgroundImages = new List<Image>();

		[SerializeField]
		private Text m_graphicsDeviceVersionText;

		[SerializeField]
		private Text m_processorTypeText;

		[SerializeField]
		private Text m_operatingSystemText;

		[SerializeField]
		private Text m_systemMemoryText;

		[SerializeField]
		private Text m_graphicsDeviceNameText;

		[SerializeField]
		private Text m_graphicsMemorySizeText;

		[SerializeField]
		private Text m_screenResolutionText;

		[SerializeField]
		private Text m_gameWindowResolutionText;

		[SerializeField]
		private Text m_gameVRResolutionText;

		private readonly List<XRDisplaySubsystem> m_displaySubsystems = new List<XRDisplaySubsystem>();

		[SerializeField]
		private float m_updateRate = 1f;

		private GraphyManager m_graphyManager;

		private RectTransform m_rectTransform;

		private Vector2 m_origPosition = Vector2.zero;

		private float m_deltaTime;

		private StringBuilder m_sb;

		private GraphyManager.ModuleState m_previousModuleState;

		private GraphyManager.ModuleState m_currentModuleState;

		private readonly string[] m_windowStrings = { "Window: ", "x", "@", "Hz", "[", "dpi]" };

		private readonly string[] m_vrStrings = { "VR: (", "*2)x", "@", "Hz" };

		private void Awake()
		{
			Init();
		}

		private void Update()
		{
			m_deltaTime += Time.unscaledDeltaTime;
			if (m_deltaTime <= 1f / m_updateRate)
			{
				return;
			}
			m_sb.Length = 0;
			m_sb.Append(m_windowStrings[0]).Append(Screen.width.ToStringNonAlloc())
				.Append(m_windowStrings[1]).Append(Screen.height.ToStringNonAlloc())
				.Append(m_windowStrings[2]).Append(((int)Screen.currentResolution.refreshRateRatio.value).ToStringNonAlloc())
				.Append(m_windowStrings[3])
				.Append(m_windowStrings[4]).Append(((int)Screen.dpi).ToStringNonAlloc())
				.Append(m_windowStrings[5]);
			m_gameWindowResolutionText.text = m_sb.ToString();
			SubsystemManager.GetSubsystems(m_displaySubsystems);
			if (m_displaySubsystems.Count > 0 && m_displaySubsystems[0].running && m_displaySubsystems[0].TryGetDisplayRefreshRate(out float refreshRate))
			{
				m_sb.Length = 0;
				m_sb.Append(m_vrStrings[0]).Append(XRSettings.eyeTextureWidth.ToStringNonAlloc())
					.Append(m_vrStrings[1]).Append(XRSettings.eyeTextureHeight.ToStringNonAlloc())
					.Append(m_vrStrings[2]).Append(Mathf.RoundToInt(refreshRate).ToStringNonAlloc())
					.Append(m_vrStrings[3]);
				m_gameVRResolutionText.text = m_sb.ToString();
			}
			m_deltaTime = 0f;
		}

		public void SetPosition(GraphyManager.ModulePosition newModulePosition, Vector2 offset)
		{
			if (newModulePosition == GraphyManager.ModulePosition.FREE)
			{
				return;
			}
			m_rectTransform.anchoredPosition = m_origPosition;
			float ySideOffset = Mathf.Abs(m_rectTransform.anchoredPosition.y) + offset.y;
			TextAnchor alignment;
			switch (newModulePosition)
			{
				case GraphyManager.ModulePosition.TOP_LEFT:
					SetAnchor(Vector2.up, new Vector2(0f, -ySideOffset));
					alignment = TextAnchor.UpperLeft;
					break;
				case GraphyManager.ModulePosition.TOP_RIGHT:
					SetAnchor(Vector2.one, new Vector2(0f, -ySideOffset));
					alignment = TextAnchor.UpperRight;
					break;
				case GraphyManager.ModulePosition.BOTTOM_LEFT:
					SetAnchor(Vector2.zero, new Vector2(0f, ySideOffset));
					alignment = TextAnchor.LowerLeft;
					break;
				case GraphyManager.ModulePosition.BOTTOM_RIGHT:
					SetAnchor(Vector2.right, new Vector2(0f, ySideOffset));
					alignment = TextAnchor.LowerRight;
					break;
				default:
					return;
			}
			m_graphicsDeviceVersionText.alignment = alignment;
			m_processorTypeText.alignment = alignment;
			m_systemMemoryText.alignment = alignment;
			m_graphicsDeviceNameText.alignment = alignment;
			m_graphicsMemorySizeText.alignment = alignment;
			m_screenResolutionText.alignment = alignment;
			m_gameWindowResolutionText.alignment = alignment;
			m_gameVRResolutionText.alignment = alignment;
			m_operatingSystemText.alignment = alignment;
		}

		private void SetAnchor(Vector2 anchor, Vector2 anchoredPosition)
		{
			m_rectTransform.anchorMax = anchor;
			m_rectTransform.anchorMin = anchor;
			m_rectTransform.anchoredPosition = anchoredPosition;
		}

		public void SetState(GraphyManager.ModuleState state, bool silentUpdate = false)
		{
			if (!silentUpdate)
			{
				m_previousModuleState = m_currentModuleState;
			}
			m_currentModuleState = state;
			bool active = state == GraphyManager.ModuleState.FULL || state == GraphyManager.ModuleState.TEXT || state == GraphyManager.ModuleState.BASIC;
			gameObject.SetActive(active);
			m_backgroundImages.SetAllActive(active && m_graphyManager.Background);
		}

		public void RestorePreviousState()
		{
			SetState(m_previousModuleState);
		}

		public void UpdateParameters()
		{
			SetColors();
			SetPosition(m_graphyManager.AdvancedModulePosition, Vector2.zero);
			SetState(m_graphyManager.AdvancedModuleState);
		}

		public void RefreshParameters()
		{
			SetColors();
			SetPosition(m_graphyManager.AdvancedModulePosition, Vector2.zero);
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
			G_IntString.Init(0, 7680);
			m_graphyManager = transform.root.GetComponentInChildren<GraphyManager>();
			m_sb = new StringBuilder();
			m_rectTransform = GetComponent<RectTransform>();
			m_origPosition = m_rectTransform.anchoredPosition;
			m_processorTypeText.text = "CPU: " + SystemInfo.processorType + " [" + SystemInfo.processorCount + " cores]";
			m_systemMemoryText.text = "RAM: " + SystemInfo.systemMemorySize + " MB";
			m_graphicsDeviceVersionText.text = "Graphics API: " + SystemInfo.graphicsDeviceVersion;
			m_graphicsDeviceNameText.text = "GPU: " + SystemInfo.graphicsDeviceName;
			m_graphicsMemorySizeText.text = "VRAM: " + SystemInfo.graphicsMemorySize + "MB. Max texture size: " + SystemInfo.maxTextureSize + "px. Shader level: " + SystemInfo.graphicsShaderLevel;
			Resolution resolution = Screen.currentResolution;
			m_screenResolutionText.text = "Screen: " + resolution.width + "x" + resolution.height + "@" + (int)resolution.refreshRateRatio.value + "Hz";
			m_operatingSystemText.text = "OS: " + SystemInfo.operatingSystem + " [" + SystemInfo.deviceType + "]";
			m_gameVRResolutionText.text = "VR: Not active";
			// The background fits the widest line.
			float preferredWidth = 0f;
			Text[] texts = GetComponentsInChildren<Text>();
			for (int i = 0; i < texts.Length; i++)
			{
				if (texts[i].preferredWidth > preferredWidth)
				{
					preferredWidth = texts[i].preferredWidth;
				}
			}
			if (m_backgroundImages.Count > 0)
			{
				RectTransform background = m_backgroundImages[0].rectTransform;
				background.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, preferredWidth + 10f);
				background.anchoredPosition = new Vector2((preferredWidth + 15f) / 2f * Mathf.Sign(background.anchoredPosition.x), background.anchoredPosition.y);
			}
			UpdateParameters();
		}
	}
}
