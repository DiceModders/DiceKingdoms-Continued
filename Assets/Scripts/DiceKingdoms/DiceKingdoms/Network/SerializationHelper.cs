using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MLAPI.Serialization;
using Unity.Mathematics;
using Utility.Inspector;

namespace DiceKingdoms.Network
{
	// Generic wire helpers. Lengths are Int32Packed; null collections throw (as in the original).
	[StructLayout((LayoutKind)0, Size = 1)]
	public readonly struct SerializationHelper
	{
		public static void WriteArray<T>(BitWriter writer, T[] array, Action<BitWriter, T> write)
		{
			writer.WriteInt32Packed(array.Length);
			for (int i = 0; i < array.Length; i++)
			{
				write(writer, array[i]);
			}
		}

		public static T[] ReadArray<T>(BitReader reader, Func<BitReader, T> read)
		{
			T[] array = new T[reader.ReadInt32Packed()];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = read(reader);
			}
			return array;
		}

		public static void WriteList<T>(BitWriter writer, List<T> list, Action<BitWriter, T> write)
		{
			int count = list.Count;
			writer.WriteInt32Packed(count);
			for (int i = 0; i < count; i++)
			{
				write(writer, list[i]);
			}
		}

		// Appends to the list (does not clear it).
		public static void ReadList<T>(BitReader reader, List<T> list, Func<BitReader, T> read)
		{
			int count = reader.ReadInt32Packed();
			list.Capacity = list.Count + count;
			for (int i = 0; i < count; i++)
			{
				list.Add(read(reader));
			}
		}

		public static void WriteDictionary<TKey, TValue>(BitWriter writer, Dictionary<TKey, TValue> dictionary, Action<BitWriter, TKey> writeKey, Action<BitWriter, TValue> writeValue)
		{
			writer.WriteInt32Packed(dictionary.Count);
			foreach (KeyValuePair<TKey, TValue> pair in dictionary)
			{
				writeKey(writer, pair.Key);
				writeValue(writer, pair.Value);
			}
		}

		// Uses the indexer, so existing keys are overwritten (does not clear the dictionary).
		public static void ReadDictionary<TKey, TValue>(BitReader reader, Dictionary<TKey, TValue> dictionary, Func<BitReader, TKey> readKey, Func<BitReader, TValue> readValue)
		{
			int count = reader.ReadInt32Packed();
			for (int i = 0; i < count; i++)
			{
				TKey key = readKey(reader);
				TValue value = readValue(reader);
				dictionary[key] = value;
			}
		}

		// Run-length encoding: length, then (runLength, value) pairs.
		public static void WriteArrayCompressed<T>(BitWriter writer, T[] array, Action<BitWriter, T> write)
		{
			writer.WriteInt32Packed(array.Length);
			if (array.Length == 0)
			{
				return;
			}
			EqualityComparer<T> comparer = EqualityComparer<T>.Default;
			T current = array[0];
			int count = 0;
			for (int i = 0; i < array.Length; i++)
			{
				if (!comparer.Equals(array[i], current))
				{
					WriteRun(writer, write, current, count);
					count = 0;
					current = array[i];
				}
				count++;
			}
			WriteRun(writer, write, current, count);
		}

		private static void WriteRun<T>(BitWriter writer, Action<BitWriter, T> write, T value, int count)
		{
			if (count > 0)
			{
				writer.WriteInt32Packed(count);
				write(writer, value);
			}
		}

		public static T[] ReadArrayCompressed<T>(BitReader reader, Func<BitReader, T> read)
		{
			T[] array = new T[reader.ReadInt32Packed()];
			int index = 0;
			while (index < array.Length)
			{
				int count = reader.ReadInt32Packed();
				T value = read(reader);
				for (int i = 0; i < count; i++)
				{
					array[index++] = value;
				}
			}
			return array;
		}

		public static void WriteNullableObject<T>(BitWriter writer, T value, Action<BitWriter, T> write) where T : class
		{
			bool hasValue = value != null;
			writer.WriteBool(hasValue);
			if (hasValue)
			{
				write(writer, value);
			}
		}

		public static T ReadNullableObject<T>(BitReader reader, Func<BitReader, T> read) where T : class
		{
			return reader.ReadBool() ? read(reader) : null;
		}

		// Original: value != (Opt<T>)(T?)null, i.e. hasValue, or a non-default value left in an empty Opt.
		public static void WriteNullableStruct<T>(BitWriter writer, Opt<T> value, Action<BitWriter, T> write) where T : struct
		{
			bool hasValue = value.hasValue || !EqualityComparer<T>.Default.Equals(value.value, default);
			writer.WriteBool(hasValue);
			if (hasValue)
			{
				write(writer, value.value);
			}
		}

		public static Opt<T> ReadNullableStruct<T>(BitReader reader, Func<BitReader, T> read) where T : struct
		{
			if (!reader.ReadBool())
			{
				return default;
			}
			return new Opt<T> { hasValue = true, value = read(reader) };
		}

		public static void WriteInt(BitWriter writer, int value)
		{
			writer.WriteInt32Packed(value);
		}

		public static void WriteInt2(BitWriter writer, int2 value)
		{
			writer.WriteInt32Packed(value.x);
			writer.WriteInt32Packed(value.y);
		}

		public static int ReadInt(BitReader reader)
		{
			return reader.ReadInt32Packed();
		}

		public static int2 ReadInt2(BitReader reader)
		{
			int x = reader.ReadInt32Packed();
			int y = reader.ReadInt32Packed();
			return new int2(x, y);
		}

		public static void WriteFloat3(BitWriter writer, float3 value)
		{
			writer.WriteVector3(value);
		}

		public static float3 ReadFloat3(BitReader reader)
		{
			return reader.ReadVector3();
		}

		public static void WriteQuaternion(BitWriter writer, quaternion value)
		{
			writer.WriteRotation(value);
		}

		public static quaternion ReadQuaternion(BitReader reader)
		{
			return reader.ReadRotation();
		}
	}
}
