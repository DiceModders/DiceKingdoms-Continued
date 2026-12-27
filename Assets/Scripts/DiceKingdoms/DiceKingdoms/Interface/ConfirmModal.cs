using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Modal popup: information (understood) or confirm (cancel / confirm), optional "don't show again" for this run.
	/// Game input actions are disabled while it is open.
	/// </summary>
	public class ConfirmModal : MonoBehaviour
	{
		private enum Kind
		{
			INFORMATION = 0,
			CONFIRM = 1
		}

		[SerializeField]
		[Header("References")]
		private Label iconLabel;

		[SerializeField]
		private Label descriptionLabel;

		[SerializeField]
		private BaseButton cancelButton;

		[SerializeField]
		private BaseButton confirmButton;

		[SerializeField]
		private BaseButton understoodButton;

		[SerializeField]
		private Toggle dontShowAgain;

		[SerializeField]
		private InputActionAsset actionAsset;

		private Kind kind;

		private Action onCancel;

		private Action onConfirm;

		private string dontShowAgainId;

		// Ids confirmed with "don't show again" (session only).
		private static readonly HashSet<string> dontShowAgainSet = new HashSet<string>();

		public bool Opened => gameObject.activeSelf;

		protected void Awake()
		{
			cancelButton.onClick += Cancel;
			confirmButton.onClick += Confirm;
			understoodButton.onClick += Confirm;
		}

		private void Cancel()
		{
			if (!gameObject.activeSelf)
				return;
			onCancel?.Invoke();
			Close();
		}

		private void Confirm()
		{
			if (!gameObject.activeSelf)
				return;
			if (dontShowAgainId != null && dontShowAgain.Value)
				dontShowAgainSet.Add(dontShowAgainId);
			onConfirm?.Invoke();
			Close();
		}

		public void OpenInformation(StructuredText icon, StructuredText description, Action onUnderstood, string dontShowAgainId)
		{
			Open(Kind.INFORMATION, icon, description, null, onUnderstood, dontShowAgainId);
		}

		public void OpenConfirm(StructuredText icon, StructuredText description, Action onCancel, Action onConfirm, string dontShowAgainId)
		{
			Open(Kind.CONFIRM, icon, description, onCancel, onConfirm, dontShowAgainId);
		}

		// An already open modal is cancelled first; a silenced id confirms at once.
		private void Open(Kind kind, StructuredText icon, StructuredText description, Action onCancel, Action onConfirm, string dontShowAgainId)
		{
			if (gameObject.activeSelf)
			{
				this.onCancel?.Invoke();
				Close();
			}
			if (dontShowAgainId != null && dontShowAgainSet.Contains(dontShowAgainId))
			{
				onConfirm?.Invoke();
				return;
			}
			this.kind = kind;
			gameObject.SetActive(true);
			cancelButton.gameObject.SetActive(kind == Kind.CONFIRM);
			confirmButton.gameObject.SetActive(kind == Kind.CONFIRM);
			understoodButton.gameObject.SetActive(kind == Kind.INFORMATION);
			iconLabel.SetText(icon);
			descriptionLabel.SetText(description);
			this.onCancel = onCancel;
			this.onConfirm = onConfirm;
			this.dontShowAgainId = dontShowAgainId;
			dontShowAgain.gameObject.SetActive(dontShowAgainId != null);
			dontShowAgain.Value = false;
			actionAsset.Disable();
		}

		public void Close()
		{
			gameObject.SetActive(false);
			onCancel = null;
			onConfirm = null;
			dontShowAgainId = null;
			dontShowAgain.Value = false;
			actionAsset.Enable();
		}
	}
}
