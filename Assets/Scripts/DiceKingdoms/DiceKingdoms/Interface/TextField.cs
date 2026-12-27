using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace DiceKingdoms.Interface
{
	/// <summary>TMP input field wrapper; OnEndEdit is raised from the field's end-edit event while enabled.</summary>
	public class TextField : MonoBehaviour
	{
		[SerializeField]
		[Header("References")]
		private TMP_InputField inputField;

		private Action m_OnEndEdit;

		private UnityAction<string> onInputEndEdit;

		public string Text
		{
			get
			{
				return inputField.text;
			}
			set
			{
				inputField.text = value;
			}
		}

		public event Action OnEndEdit
		{
			add => m_OnEndEdit += value;
			remove => m_OnEndEdit -= value;
		}

		public void Select()
		{
			inputField.Select();
			inputField.ActivateInputField();
		}

		public void Clear()
		{
			inputField.text = string.Empty;
		}

		protected void OnEnable()
		{
			inputField.onEndEdit.AddListener(onInputEndEdit ??= CallOnEndEdit);
		}

		protected void OnDisable()
		{
			if (onInputEndEdit != null)
				inputField.onEndEdit.RemoveListener(onInputEndEdit);
		}

		private void CallOnEndEdit(string context)
		{
			m_OnEndEdit?.Invoke();
		}
	}
}
