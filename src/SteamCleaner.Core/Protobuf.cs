using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core
{
    /// <summary>Just enough of the protobuf wire format to read Battle.net's product.db.</summary>
    public sealed class ProtobufMessage
    {
        private readonly List<KeyValuePair<int, byte[]>> blocks = new List<KeyValuePair<int, byte[]>>();

        public IEnumerable<byte[]> Blocks(int field) => blocks.Where(b => b.Key == field).Select(b => b.Value);

        public ProtobufMessage Message(int field)
        {
            var data = Blocks(field).LastOrDefault();
            return data == null ? null : Parse(data);
        }

        public string Text(int field)
        {
            var data = Blocks(field).LastOrDefault();
            return data == null ? null : Encoding.UTF8.GetString(data);
        }

        public static ProtobufMessage Parse(byte[] data)
        {
            var message = new ProtobufMessage();
            var position = 0;
            while (position < data.Length)
            {
                var tag = ReadVarint(data, ref position);
                ulong length;
                switch (tag & 7)
                {
                    case 0:
                        ReadVarint(data, ref position);
                        continue;
                    case 1:
                        length = 8;
                        break;
                    case 2:
                        length = ReadVarint(data, ref position);
                        break;
                    case 5:
                        length = 4;
                        break;
                    default:
                        throw new FormatException("Unknown protobuf wire type");
                }
                if (length > (ulong) (data.Length - position)) throw new FormatException("Truncated protobuf data");
                if ((tag & 7) == 2)
                {
                    var block = new byte[length];
                    Array.Copy(data, position, block, 0, block.Length);
                    message.blocks.Add(new KeyValuePair<int, byte[]>((int) (tag >> 3), block));
                }
                position += (int) length;
            }
            return message;
        }

        private static ulong ReadVarint(byte[] data, ref int position)
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                if (position >= data.Length) throw new FormatException("Truncated protobuf data");
                var b = data[position++];
                value |= (ulong) (b & 0x7F) << shift;
                if ((b & 0x80) == 0) return value;
            }
            throw new FormatException("Invalid protobuf number");
        }
    }
}
