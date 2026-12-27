using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class ErrorPopup : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private BaseButton closeButton;

		[SerializeField]
		private Label titleLabel;

		[SerializeField]
		private Label detailsLabel;

		public bool Opened => gameObject.activeSelf;

		protected void Awake()
		{
			closeButton.onClick += Close;
		}

		public void Open(StructuredText title, StructuredText details)
		{
			gameObject.SetActive(true);
			titleLabel.SetText(title);
			detailsLabel.SetText(details);
		}

		public void Close()
		{
			gameObject.SetActive(false);
		}
	}
}
