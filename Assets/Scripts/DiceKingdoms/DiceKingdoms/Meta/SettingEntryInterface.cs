using DiceKingdoms.Interface;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	/// <summary>One row of a settings panel: a label and a holder for the setting's widget.</summary>
	public class SettingEntryInterface : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private Label label;

		[SerializeField]
		private RectTransform contentHolder;

		public StructuredText Label
		{
			set
			{
				label.SetText(value);
			}
		}

		/// <summary>Rebuild: where the row's widget lives (rows built by code).</summary>
		public RectTransform ContentHolder => contentHolder;

		/// <summary>Replaces the holder's children (deferred Destroy) with an instance of the prefab.</summary>
		public T InstantiateContent<T>(T contentPrefab) where T : MonoBehaviour
		{
			for (int i = 0; i < contentHolder.childCount; i++)
				Destroy(contentHolder.GetChild(i).gameObject);
			return Instantiate(contentPrefab, contentHolder);
		}
	}
}
