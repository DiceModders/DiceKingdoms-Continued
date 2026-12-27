using System;
using System.IO;
using DiceKingdoms.Game;
using DiceKingdoms.Interface;
using MLAPI.Serialization;
using MLAPI.Serialization.Pooled;
using UnityEngine;

namespace DiceKingdoms.Network
{
	[RequireComponent(typeof(ResourceAmountSerialization))]
	[RequireComponent(typeof(BuildingSerialization))]
	[RequireComponent(typeof(DisasterSerialization))]
	[RequireComponent(typeof(PlayerColorSerialization))]
	[ExecuteAlways]
	[RequireComponent(typeof(TechnologySerialization))]
	public class StructuredTextSerialization : MonoBehaviour
	{
		private enum TextElementType
		{
			RAW = 0,
			LOCALIZED = 1,
			INTEGER = 2,
			RESOURCE = 3,
			PLAYER = 4,
			TEAM = 5,
			DISASTER = 6,
			BUILDING_TYPE = 7,
			DICE = 8,
			UNIT = 9,
			TECHNOLOGY = 10,
			OTHER_ICON = 11,
			COLOR_START = 12,
			COLOR_END = 13,
			ARRAY = 14
		}

		private ResourceAmountSerialization resourceAmountSerialization;

		private BuildingSerialization buildingSerialization;

		private DisasterSerialization disasterSerialization;

		private CombatSerialization combatSerialization;

		private TechnologySerialization technologySerialization;

		private PlayerColorSerialization playerColorSerialization;

		private Action<BitWriter, ITextElement> writeElement;

		private Func<BitReader, ITextElement> readElement;

		private SerializationManager.CustomSerializationDelegate<StructuredText> onSerializeText;

		private SerializationManager.CustomDeserializationDelegate<StructuredText> onDeserializeText;

		protected void Awake()
		{
			resourceAmountSerialization = GetComponent<ResourceAmountSerialization>();
			buildingSerialization = GetComponent<BuildingSerialization>();
			disasterSerialization = GetComponent<DisasterSerialization>();
			combatSerialization = GetComponent<CombatSerialization>();
			technologySerialization = GetComponent<TechnologySerialization>();
			playerColorSerialization = GetComponent<PlayerColorSerialization>();
		}

		private void OnEnable()
		{
			SerializationManager.RegisterSerializationHandlers(
				onSerializeText ??= SerializeText,
				onDeserializeText ??= DeserializeText);
		}

		private void OnDisable()
		{
			SerializationManager.RemoveSerializationHandlers<StructuredText>();
		}

		// One raw byte.
		private void WriteTextElementType(BitWriter writer, TextElementType type)
		{
			writer.WriteByte((byte)type);
		}

		private TextElementType ReadTextElementType(BitReader reader)
		{
			return (TextElementType)reader.ReadByte();
		}

		// Type byte + payload. Null or unknown elements write nothing.
		// Kept from the original: Localized is tagged RAW (0) and Dice is tagged BUILDING_TYPE (7),
		// so neither round-trips; the bytes must stay identical for crossplay.
		public void WriteITextElement(BitWriter writer, ITextElement textElement)
		{
			switch (textElement)
			{
				case ITextElement.Raw raw:
					WriteTextElementType(writer, TextElementType.RAW);
					writer.WriteStringPacked(raw.value);
					break;
				case ITextElement.Localized localized:
					WriteTextElementType(writer, TextElementType.RAW);
					writer.WriteStringPacked(localized.key);
					SerializationHelper.WriteArray(writer, localized.arguments, writeElement ??= WriteITextElement);
					break;
				case ITextElement.Integer integer:
					WriteTextElementType(writer, TextElementType.INTEGER);
					writer.WriteInt32(integer.value);
					break;
				case ITextElement.Resource resource:
					WriteTextElementType(writer, TextElementType.RESOURCE);
					resourceAmountSerialization.WriteResource(writer, resource.value);
					break;
				case ITextElement.Player player:
					WriteTextElementType(writer, TextElementType.PLAYER);
					writer.WriteObjectPacked(player.value);
					break;
				case ITextElement.Team team:
					WriteTextElementType(writer, TextElementType.TEAM);
					playerColorSerialization.WriteTeam(writer, team.value);
					break;
				case ITextElement.Disaster disaster:
					WriteTextElementType(writer, TextElementType.DISASTER);
					disasterSerialization.WriteDisaster(writer, disaster.value);
					break;
				case ITextElement.BuildingType buildingType:
					WriteTextElementType(writer, TextElementType.BUILDING_TYPE);
					buildingSerialization.WriteBuildingType(writer, buildingType.value);
					writer.WriteObjectPacked(buildingType.player);
					break;
				case ITextElement.Dice dice:
					WriteTextElementType(writer, TextElementType.BUILDING_TYPE);
					buildingSerialization.WriteBuildingType(writer, dice.value);
					break;
				case ITextElement.Unit unit:
					WriteTextElementType(writer, TextElementType.UNIT);
					combatSerialization.WriteUnitType(writer, unit.value);
					writer.WriteObjectPacked(unit.player);
					break;
				case ITextElement.Technology technology:
					WriteTextElementType(writer, TextElementType.TECHNOLOGY);
					technologySerialization.WriteTechnology(writer, technology.value);
					writer.WriteObjectPacked(technology.player);
					break;
				case ITextElement.OtherIcon otherIcon:
					WriteTextElementType(writer, TextElementType.OTHER_ICON);
					writer.WriteStringPacked(otherIcon.iconName);
					break;
				case ITextElement.IStyle.IColor.Start colorStart:
					WriteTextElementType(writer, TextElementType.COLOR_START);
					writer.WriteColor(colorStart.color);
					break;
				case ITextElement.IStyle.IColor.End _:
					WriteTextElementType(writer, TextElementType.COLOR_END);
					break;
				case ITextElement.Array array:
					WriteTextElementType(writer, TextElementType.ARRAY);
					SerializationHelper.WriteArray(writer, array.values, writeElement ??= WriteITextElement);
					break;
			}
		}

		public ITextElement ReadITextElement(BitReader reader)
		{
			switch (ReadTextElementType(reader))
			{
				case TextElementType.RAW:
					return new ITextElement.Raw { value = reader.ReadStringPacked().ToString() };
				case TextElementType.LOCALIZED:
				{
					string key = reader.ReadStringPacked().ToString();
					ITextElement[] arguments = SerializationHelper.ReadArray(reader, readElement ??= ReadITextElement);
					return new ITextElement.Localized { key = key, arguments = arguments };
				}
				case TextElementType.INTEGER:
					return new ITextElement.Integer { value = reader.ReadInt32() };
				case TextElementType.RESOURCE:
					return new ITextElement.Resource { value = resourceAmountSerialization.ReadResource(reader) };
				case TextElementType.PLAYER:
				{
					// Setter throws on a null player, as in the original.
					ITextElement.Player element = default;
					element.value = (Player)reader.ReadObjectPacked(typeof(Player));
					return element;
				}
				case TextElementType.TEAM:
				{
					ITextElement.Team element = default;
					element.value = playerColorSerialization.ReadTeam(reader);
					return element;
				}
				case TextElementType.DISASTER:
					return new ITextElement.Disaster { value = disasterSerialization.ReadDisaster(reader) };
				case TextElementType.BUILDING_TYPE:
				{
					ITextElement.BuildingType element = default;
					element.value = buildingSerialization.ReadBuildingType(reader);
					element.player = (Player)reader.ReadObjectPacked(typeof(Player));
					return element;
				}
				case TextElementType.DICE:
					// The original decodes DICE as a BuildingType element without a player.
					return new ITextElement.BuildingType { value = buildingSerialization.ReadBuildingType(reader) };
				case TextElementType.UNIT:
				{
					ITextElement.Unit element = default;
					element.value = combatSerialization.ReadUnitType(reader);
					element.player = (Player)reader.ReadObjectPacked(typeof(Player));
					return element;
				}
				case TextElementType.TECHNOLOGY:
				{
					ITextElement.Technology element = default;
					element.value = technologySerialization.ReadTechnology(reader);
					element.player = (Player)reader.ReadObjectPacked(typeof(Player));
					return element;
				}
				case TextElementType.OTHER_ICON:
					return new ITextElement.OtherIcon { iconName = reader.ReadStringPacked().ToString() };
				case TextElementType.COLOR_START:
					return new ITextElement.IStyle.IColor.Start { color = reader.ReadColor() };
				case TextElementType.COLOR_END:
					return default(ITextElement.IStyle.IColor.End);
				case TextElementType.ARRAY:
					return new ITextElement.Array { values = SerializationHelper.ReadArray(reader, readElement ??= ReadITextElement) };
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		// Elements array (Int32Packed length + elements).
		public void WriteStructuredText(BitWriter writer, StructuredText structuredText)
		{
			SerializationHelper.WriteArray(writer, structuredText.Elements, writeElement ??= WriteITextElement);
		}

		public StructuredText ReadStructuredText(BitReader reader)
		{
			return new StructuredText(SerializationHelper.ReadArray(reader, readElement ??= ReadITextElement));
		}

		private void SerializeText(Stream stream, StructuredText instance)
		{
			using PooledBitWriter writer = PooledBitWriter.Get(stream);
			WriteStructuredText(writer, instance);
		}

		private StructuredText DeserializeText(Stream stream)
		{
			using PooledBitReader reader = PooledBitReader.Get(stream);
			return ReadStructuredText(reader);
		}
	}
}
