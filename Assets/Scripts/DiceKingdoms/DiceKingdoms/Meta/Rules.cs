using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Utility.Input;

namespace DiceKingdoms.Meta
{
	/// <summary>
	/// Rules window (menu and in game). Its building / unit / tech pages render with <see cref="Skins"/>
	/// (local player's skins in game, else Europe) and refresh on <see cref="OnSkinsChange"/> when the
	/// civilization dropdown changes. Switching tab scrolls back to the top.
	/// </summary>
	public class Rules : ToggleableWindow
	{
		[SerializeField]
		[Header("References")]
		private PlayerColors playerColors;

		[SerializeField]
		private SkinRegistry skinRegistry;

		[SerializeField]
		private BaseButton closeButton;

		[SerializeField]
		private InputActionReference closeAction;

		[SerializeField]
		private TabArea tabArea;

		[SerializeField]
		private ScrollRect scrollRect;

		[SerializeField]
		private DiceKingdoms.Interface.Dropdown civilizationDropdown;

		private PlayerSkins skins;

		private Action m_OnSkinsChange;

		public PlayerSkins Skins => skins;

		/// <summary>Local player's colour in game, else the first player colour.</summary>
		public PlayerColor PlayerColor
		{
			get
			{
				Player local = Player.LocalPlayer;
				PlayerColor color = local != null ? local.Color : null;
				return color ?? playerColors.Colors[0];
			}
		}

		public event Action OnSkinsChange
		{
			add => m_OnSkinsChange += value;
			remove => m_OnSkinsChange -= value;
		}

		protected void Awake()
		{
			closeButton.onClick += Close;
			Array civilizations = Enum.GetValues(typeof(Civilization));
			List<(StructuredText label, object value)> entries = new List<(StructuredText label, object value)>(civilizations.Length);
			foreach (Civilization civilization in civilizations)
				entries.Add((new StructuredText($"{ITextElement.L(string.Format("civilization.{0}.name", civilization))}"), civilization));
			civilizationDropdown.SetEntries(entries);
		}

		protected void OnEnable()
		{
			closeAction.action.AddCallback(InputClose);
			tabArea.OnSelectTab += OnSelectTab;
			civilizationDropdown.onSelect += OnSelectCivilization;
			Player local = Player.LocalPlayer;
			PlayerSkins localSkins = local != null ? local.Skins : null;
			skins = localSkins != null ? localSkins.Clone() : new PlayerSkins(Civilization.EUROPE, skinRegistry);
			civilizationDropdown.SelectedValue = skins.Civilization;
		}

		protected void OnDisable()
		{
			closeAction.action.RemoveCallback(InputClose);
			tabArea.OnSelectTab -= OnSelectTab;
			civilizationDropdown.onSelect -= OnSelectCivilization;
		}

		private void OnSelectCivilization(object civilization)
		{
			OnSelectCivilization((Civilization)civilization);
		}

		private void OnSelectCivilization(Civilization civilization)
		{
			skins.Civilization = civilization;
			m_OnSkinsChange?.Invoke();
		}

		private void OnSelectTab(TabArea.TabDefinition tab)
		{
			scrollRect.normalizedPosition = Vector2.up;
		}

		private void InputClose(InputAction.CallbackContext context)
		{
			if (context.performed)
				Close();
		}
	}
}
