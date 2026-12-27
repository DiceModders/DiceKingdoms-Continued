using System;

namespace DiceKingdoms.Interface
{
	/// <summary>Text rendered from a state; re-rendered and pushed to bound labels only when the state changes.</summary>
	public class StatefulText<T> where T : IEquatable<T>
	{
		private T state;

		private readonly Func<T, StructuredText> render;

		private Action<StructuredText> m_OnChange;

		public StructuredText Text { get; private set; }

		public T State
		{
			get => state;
			set
			{
				if (value.Equals(state))
					return;
				state = value;
				Apply();
			}
		}

		public event Action<StructuredText> OnChange
		{
			add => m_OnChange += value;
			remove => m_OnChange -= value;
		}

		public StatefulText(T state, Func<T, StructuredText> render)
		{
			this.state = state;
			this.render = render;
			Apply();
		}

		public void Bind(Label label)
		{
			label.SetText(Text);
			OnChange += label.SetText;
		}

		public void Unbind(Label label)
		{
			OnChange -= label.SetText;
		}

		private void Apply()
		{
			Text = render(state);
			m_OnChange?.Invoke(Text);
		}
	}
}
