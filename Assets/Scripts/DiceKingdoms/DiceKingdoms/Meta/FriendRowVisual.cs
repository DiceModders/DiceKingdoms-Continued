using DiceKingdoms.Interface;
using Steamworks;
using UnityEngine;

namespace DiceKingdoms.Meta
{
	public class FriendRowVisual : MonoBehaviour
	{
		[Header("References")]
		[SerializeField]
		private FriendVisual friend;

		[SerializeField]
		private Label label;

		private StatefulText<(StructuredText name, StructuredText status)> statefulText;

		public SteamId FriendId
		{
			get => friend.FriendId;
			set => friend.FriendId = value;
		}

		/// <summary>Label = "{name}\n<size=80%>{status}" following the FriendVisual's stateful texts.</summary>
		protected void Start()
		{
			friend.statefulName.OnChange += OnNameChange;
			friend.statefulStatus.OnChange += OnStatusChange;
			statefulText = new StatefulText<(StructuredText name, StructuredText status)>(
				(friend.statefulName.Text, friend.statefulStatus.Text), Render);
			statefulText.Bind(label);
		}

		private void OnNameChange(StructuredText name) => statefulText.State = (name, statefulText.State.status);

		private void OnStatusChange(StructuredText status) => statefulText.State = (statefulText.State.name, status);

		private static StructuredText Render((StructuredText name, StructuredText status) state) =>
			new StructuredText($"{state.name}\n<size=80%>{state.status}");
	}
}
