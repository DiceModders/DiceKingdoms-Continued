using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Utility.UI;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Wraps a sprite-swap UGUI Button: forwards clicks to onClick, derives the visual state from the sprite the
	/// Button shows and raises onStateChange, plays click/hover sounds and shows the hover cursor.
	/// The state is re-read when the target graphic is dirtied (the Button swaps its sprite), not every frame.
	/// </summary>
	public abstract class BaseButton : MonoBehaviour
	{
		public enum State
		{
			DISABLED = 0,
			READY = 1,
			HOVERED = 2,
			PRESSED = 3
		}

		public Action onClick = NoClick;

		public Action<State, State> onStateChange;

		[Header("References")]
		[SerializeField]
		private Button unityButton;

		[SerializeField]
		private CursorVariation hooverCursor;

		[SerializeField]
		[Header("Sounds")]
		private Sound clickSound;

		[SerializeField]
		private Sound hoverSound;

		private AudioSources audioSources;

		private Vector2 topRestPosition;

		// Texture shown per state (original lookup; fallback when the sprites themselves do not match).
		private Dictionary<Texture, State> stateSprites;

		private State state;

		private CursorHelper.Override? cursorOverride;

		/// <summary>Hover cursor priority over plain HooverCursor areas (original 10).</summary>
		private const float HOVER_CURSOR_PRIORITY = 10f;

		private Graphic targetGraphic;

		private Image targetImage;

		private Sprite readySprite;

		private Sprite disabledSprite;

		private Sprite hoveredSprite;

		private Sprite pressedSprite;

		private UnityAction onUnityClick;

		private UnityAction onGraphicDirty;

		/// <summary>Rebuild: raised when Interactable really changes (lets dependents react without polling).</summary>
		public Action<bool> onInteractableChange;

		public bool Interactable
		{
			get => unityButton.interactable;
			set
			{
				if (stateSprites == null)
					InitStateSprites();
				if (unityButton.interactable == value)
					return;
				unityButton.interactable = value;
				// The Button swapped its sprite synchronously; a disabled target graphic raised no dirty callback for it.
				if (isActiveAndEnabled)
					RefreshState();
				onInteractableChange?.Invoke(value);
			}
		}

		private static void NoClick()
		{
		}

		// Normal -> READY, disabled -> DISABLED, highlighted -> HOVERED, pressed -> PRESSED (selected is not mapped).
		private void InitStateSprites()
		{
			if (stateSprites != null)
				return;
			stateSprites = new Dictionary<Texture, State>(4);
			targetGraphic = unityButton.targetGraphic;
			targetImage = targetGraphic as Image;
			SpriteState sprites = unityButton.spriteState;
			readySprite = targetImage != null ? targetImage.sprite : null;
			disabledSprite = sprites.disabledSprite;
			hoveredSprite = sprites.highlightedSprite;
			pressedSprite = sprites.pressedSprite;
			// Insertion order as in the original: a shared texture maps to the later state.
			if (targetGraphic != null && targetGraphic.mainTexture != null)
				stateSprites[targetGraphic.mainTexture] = State.READY;
			if (disabledSprite != null)
				stateSprites[disabledSprite.texture] = State.DISABLED;
			if (hoveredSprite != null)
				stateSprites[hoveredSprite.texture] = State.HOVERED;
			if (pressedSprite != null)
				stateSprites[pressedSprite.texture] = State.PRESSED;
		}

		protected virtual void Awake()
		{
			audioSources = AudioSources.instance;
			InitStateSprites();
			state = State.READY;
			onClick += PlayClickSound;
			onStateChange += OnStateFeedback;
		}

		protected void Start()
		{
			unityButton.onClick.AddListener(onUnityClick ??= InvokeClick);
			onStateChange?.Invoke(state, state);
			if (targetGraphic != null)
			{
				targetGraphic.RegisterDirtyVerticesCallback(onGraphicDirty ??= RefreshState);
				// A disabled target graphic (lobby castle / pennant, Discord / Steam) never dirties: re-read on the Button's events.
				if (!targetGraphic.enabled && !unityButton.TryGetComponent(out ButtonStateRelay _))
					unityButton.gameObject.AddComponent<ButtonStateRelay>().owner = this;
			}
			RefreshState();
		}

		// No Update: the original polled the shown texture every frame; the Button's sprite swap dirties the graphic instead.

		protected void OnDisable()
		{
			if (cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.Value);
				cursorOverride = null;
			}
		}

		private void OnDestroy()
		{
			if (targetGraphic != null && onGraphicDirty != null)
				targetGraphic.UnregisterDirtyVerticesCallback(onGraphicDirty);
			if (unityButton != null && onUnityClick != null)
				unityButton.onClick.RemoveListener(onUnityClick);
		}

		private void InvokeClick()
		{
			onClick?.Invoke();
		}

		internal void RefreshState()
		{
			if (!TryResolveState(out State newState) || newState == state)
				return;
			State previous = state;
			state = newState;
			onStateChange?.Invoke(previous, newState);
		}

		private bool TryResolveState(out State resolved)
		{
			if (targetImage != null)
			{
				Sprite shown = targetImage.overrideSprite;
				if (shown != null)
				{
					// Later states win when sprites are shared, as with the original texture lookup.
					if (shown == pressedSprite) { resolved = State.PRESSED; return true; }
					if (shown == hoveredSprite) { resolved = State.HOVERED; return true; }
					if (shown == disabledSprite) { resolved = State.DISABLED; return true; }
					if (shown == readySprite) { resolved = State.READY; return true; }
				}
			}
			if (targetGraphic != null)
			{
				Texture texture = targetGraphic.mainTexture;
				if (texture != null && stateSprites.TryGetValue(texture, out resolved))
					return true;
			}
			resolved = state;
			return false;
		}

		private void PlayClickSound()
		{
			AudioSources audio = Audio();
			if (audio != null)
				audio.Play(clickSound, null);
		}

		// Hover sound and cursor on entering HOVERED; the cursor stays while PRESSED and ends otherwise.
		private void OnStateFeedback(State previousState, State newState)
		{
			if (previousState == State.HOVERED && newState == State.HOVERED)
				return;
			if (previousState != State.HOVERED && newState == State.HOVERED)
			{
				AudioSources audio = Audio();
				if (audio != null)
					audio.Play(hoverSound, null);
				if (!cursorOverride.HasValue)
					cursorOverride = CursorHelper.StartOverride(hooverCursor, HOVER_CURSOR_PRIORITY);
				return;
			}
			if (newState != State.PRESSED && cursorOverride.HasValue)
			{
				CursorHelper.EndOverride(cursorOverride.Value);
				cursorOverride = null;
			}
		}

		private AudioSources Audio()
		{
			if (audioSources == null)
				audioSources = AudioSources.instance;
			return audioSources;
		}
	}
}
