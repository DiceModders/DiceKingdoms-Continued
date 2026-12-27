using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// One cell of a scoreboard row: ping, a resource (with the send button), population or the technologies.
	public class ScoreboardStat : MonoBehaviour
	{
		private interface IBehavior
		{
			void Bind(ScoreboardStat stat);

			void Update();
		}

		private abstract class StateBehavior<TState> : IBehavior where TState : IEquatable<TState>
		{
			private StatefulText<TState> statefulText;

			private readonly Island island;

			private BaseButton button;

			// Rebuild: last written button state.
			private bool? shownActive;

			protected Island Island => island;

			protected Player Owner => Island.Owner;

			protected GameState GameState => Island.GameState;

			protected Color Color => Owner.Color.Color;

			protected virtual bool ButtonActive => false;

			protected virtual bool ButtonClickable => false;

			protected StateBehavior(Island island)
			{
				this.island = island;
				statefulText = new StatefulText<TState>(default, Render);
			}

			public void Bind(ScoreboardStat stat)
			{
				statefulText.Bind(stat.label);
				button = stat.button;
				if (button != null)
				{
					button.gameObject.SetActive(ButtonActive);
					button.onClick += Click;
				}
			}

			public void Update()
			{
				statefulText.State = CurrentState();
				if (button == null)
				{
					return;
				}
				bool active = ButtonActive;
				if (shownActive != active)
				{
					shownActive = active;
					button.gameObject.SetActive(active);
				}
				button.Interactable = ButtonClickable;
			}

			private void Click()
			{
				if (ButtonActive && ButtonClickable)
				{
					OnClick();
				}
			}

			protected abstract TState CurrentState();

			protected abstract StructuredText Render(TState state);

			protected virtual void OnClick()
			{
			}
		}

		// AI / disconnected / host icon, else "<colour>{ping} ms".
		private class PingBehavior : StateBehavior<(bool ai, bool disconnected, bool host, ulong ping)>
		{
			public PingBehavior(Island island) : base(island)
			{
			}

			protected override (bool, bool, bool, ulong) CurrentState()
			{
				Player owner = Owner;
				return (owner.IsAI, !owner.IsConnected, owner.IsOwnedByServer, owner.Ping);
			}

			protected override StructuredText Render((bool ai, bool disconnected, bool host, ulong ping) state)
			{
				if (state.ai)
				{
					return new StructuredText($"{(ITextElement)ITextElement.OtherIcon.AI}");
				}
				if (state.disconnected)
				{
					return new StructuredText($"{(ITextElement)ITextElement.OtherIcon.DISCONNECTED}");
				}
				if (state.host)
				{
					return new StructuredText($"{(ITextElement)ITextElement.OtherIcon.HOST}");
				}
				return new StructuredText($"{Color}{(int)state.ping} ms{ITextElement.IStyle.IColor.End.INSTANCE}");
			}
		}

		// "<colour>{stored} {icon}"; the button sends that resource to the row's player through the local player's
		// build data (market required, same team in team mode, not to oneself, not when defeated).
		private class ResourceBehavior : StateBehavior<(int quantity, Resource resource)>
		{
			private readonly Resource resource;

			protected override bool ButtonActive
			{
				get
				{
					GameState gameState = GameState;
					Player local = Player.LocalPlayer;
					if (gameState.buildPhase.State != PhaseState.ACTIVE || local.IsDefeated || Owner == local)
					{
						return false;
					}
					if (gameState.LobbySettings.Teams && !Team.Same(Owner, local))
					{
						return false;
					}
					BuildData data = gameState.buildPhase.Data(gameState.Island(local));
					return data != null && data.AvailableMarket.HasValue;
				}
			}

			// The receiver is not full and the local player has some.
			protected override bool ButtonClickable
			{
				get
				{
					ResourceStorage storage = Island.statistics.Storage;
					if (storage.capacity[resource] <= storage.stored[resource])
					{
						return false;
					}
					return GameState.Island(Player.LocalPlayer).statistics.Storage.stored[resource] > 0;
				}
			}

			public ResourceBehavior(Island island, Resource resource) : base(island)
			{
				this.resource = resource;
			}

			protected override (int, Resource) CurrentState()
			{
				return (Island.statistics.Storage.stored[resource], resource);
			}

			protected override StructuredText Render((int quantity, Resource resource) state)
			{
				return new StructuredText($"{Color}{state.quantity} {state.resource}{ITextElement.IStyle.IColor.End.INSTANCE}");
			}

			// 1 per click, 5 with Shift, 10 with Ctrl, capped by the local stock.
			protected override void OnClick()
			{
				Keyboard keyboard = Keyboard.current;
				int count = 1;
				if (keyboard != null)
				{
					if (keyboard.ctrlKey.isPressed)
					{
						count = 10;
					}
					else if (keyboard.shiftKey.isPressed)
					{
						count = 5;
					}
				}
				GameState gameState = GameState;
				Island local = gameState.Island(Player.LocalPlayer);
				int stored = local.statistics.Storage.stored[resource];
				if (count < stored)
				{
					stored = count;
				}
				ResourceAmount amount = ResourceAmount.ZERO;
				amount[resource] = stored;
				gameState.buildPhase.Data(local).SendResources(Owner, amount);
			}
		}

		private class PopulationBehavior : StateBehavior<int>
		{
			public PopulationBehavior(Island island) : base(island)
			{
			}

			protected override int CurrentState()
			{
				return Island.grid.Population;
			}

			protected override StructuredText Render(int state)
			{
				return new StructuredText($"{Color}{state} {(ITextElement)ITextElement.OtherIcon.POPULATION}{ITextElement.IStyle.IColor.End.INSTANCE}");
			}
		}

		// Icons of the learnt technologies that cost at least 30 and have their own icon.
		private class TechnologiesBehavior : StateBehavior<int>
		{
			public TechnologiesBehavior(Island island) : base(island)
			{
			}

			protected override int CurrentState()
			{
				return Island.statistics.LearntTechnologies.Count;
			}

			protected override StructuredText Render(int state)
			{
				StructuredText text = StructuredText.EMPTY;
				IList<Technology> learnt = Island.statistics.LearntTechnologies;
				Player owner = Owner;
				for (int i = 0; i < learnt.Count; i++)
				{
					Technology technology = learnt[i];
					if (technology.cost.Total > 29 && technology is IconTechnology)
					{
						text += $"{(technology, owner)}  ";
					}
				}
				return text;
			}
		}

		[Header("References")]
		[SerializeField]
		private BaseButton button;

		[SerializeField]
		private Label label;

		private IBehavior behavior;

		public void InitPing(Island island)
		{
			Init(new PingBehavior(island));
		}

		public void InitResource(Island island, Resource resource)
		{
			Init(new ResourceBehavior(island, resource));
		}

		public void InitPopulation(Island island)
		{
			Init(new PopulationBehavior(island));
		}

		public void InitTechnologies(Island island)
		{
			Init(new TechnologiesBehavior(island));
		}

		private void Init(IBehavior behavior)
		{
			this.behavior = behavior;
			behavior.Bind(this);
		}

		protected void Update()
		{
			behavior?.Update();
		}
	}
}
