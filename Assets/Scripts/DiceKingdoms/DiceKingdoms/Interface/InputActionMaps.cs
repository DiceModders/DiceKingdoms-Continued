using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceKingdoms.Interface
{
	// Named action maps of the input asset. StartDisable returns a token: the map stays disabled while any token lives.
	[CreateAssetMenu(fileName = "InputActionMaps", menuName = "Dice-Kingdoms/InputActionMaps", order = 0)]
	public class InputActionMaps : ScriptableObject
	{
		public class InputMapToggle
		{
			public InputActionMap inputMap;

			public HashSet<DisableToken> liveTokens = new HashSet<DisableToken>();

			public InputMapToggle(InputActionMap inputMap)
			{
				this.inputMap = inputMap;
			}

			public void StartDisable(DisableToken token)
			{
				if (liveTokens.Count == 0)
				{
					inputMap.Disable();
				}
				liveTokens.Add(token);
			}

			public void StopDisable(DisableToken token)
			{
				if (liveTokens.Remove(token) && liveTokens.Count == 0)
				{
					inputMap.Enable();
				}
			}
		}

		public readonly struct DisableToken : System.IEquatable<DisableToken>
		{
			private readonly uint token;

			private readonly InputMapToggle toggle;

			public DisableToken(ref Unity.Mathematics.Random random, InputMapToggle toggle)
			{
				token = random.NextUInt();
				this.toggle = toggle;
			}

			public void Stop()
			{
				toggle?.StopDisable(this);
			}

			public bool Equals(DisableToken other)
			{
				return token == other.token;
			}

			public override bool Equals(object obj)
			{
				return obj is DisableToken other && token == other.token;
			}

			public override int GetHashCode()
			{
				return (int)token;
			}
		}

		[Header("References")]
		[SerializeField]
		private InputActionAsset asset;

		private Unity.Mathematics.Random random;

		private Dictionary<InputActionMap, InputMapToggle> togglesByInputMap = new Dictionary<InputActionMap, InputMapToggle>();

		public InputActionMap Camera { get; private set; }

		public InputActionMap Building { get; private set; }

		public InputActionMap Interface { get; private set; }

		protected void OnEnable()
		{
			random.state = 0x31818c;
			Camera = asset.FindActionMap("Camera", true);
			Building = asset.FindActionMap("Building", true);
			Interface = asset.FindActionMap("Interface", true);
		}

		public DisableToken StartDisable(InputActionMap inputMap)
		{
			if (!togglesByInputMap.TryGetValue(inputMap, out InputMapToggle toggle))
			{
				toggle = new InputMapToggle(inputMap);
				togglesByInputMap[inputMap] = toggle;
			}
			DisableToken token = new DisableToken(ref random, toggle);
			toggle.StartDisable(token);
			return token;
		}
	}
}
