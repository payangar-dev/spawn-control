using System;
using System.IO;
using System.Text;

namespace SpawnControl.Core
{
    /// <summary>
    /// Bytes of a network message: a format number, then a fixed number of UTF-8 strings. Kept apart from the
    /// game's networking so the format can be tested.
    /// </summary>
    public static class SyncMessage
    {
        private const byte Format = 1;

        public static byte[] Encode(params string[] fields)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(Format);
                    writer.Write(fields.Length);
                    foreach (var field in fields)
                    {
                        writer.Write(field);
                    }
                }
                return stream.ToArray();
            }
        }

        /// <summary>The message's strings, or null when the bytes are not a message of this format with <paramref name="count"/> strings.</summary>
        public static string[]? Decode(byte[] payload, int count)
        {
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), new UTF8Encoding(false, true)))
                {
                    if (reader.ReadByte() != Format || reader.ReadInt32() != count)
                    {
                        return null;
                    }
                    var fields = new string[count];
                    for (var i = 0; i < count; i++)
                    {
                        fields[i] = reader.ReadString();
                    }
                    return reader.BaseStream.Position == payload.Length ? fields : null;
                }
            }
            catch (Exception e) when (e is EndOfStreamException || e is IOException || e is FormatException || e is ArgumentException)
            {
                return null;
            }
        }
    }
}
