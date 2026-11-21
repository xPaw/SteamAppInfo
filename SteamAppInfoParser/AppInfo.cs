using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using ValveKeyValue;

namespace SteamAppInfoParser
{
    class AppInfo
    {
        public EUniverse Universe { get; set; }

        public List<App> Apps { get; set; } = [];

        /// <summary>
        /// Opens and reads the given filename.
        /// </summary>
        /// <param name="filename">The file to open and read.</param>
        public void Read(string filename)
        {
            using var fs = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Read(fs);
        }

        /// <summary>
        /// Reads the given <see cref="Stream"/>.
        /// </summary>
        /// <param name="input">The input <see cref="Stream"/> to read from.</param>
        public void Read(Stream input)
        {
            using var reader = new BinaryReader(input);
            var magic = reader.ReadUInt32();

            var version = magic & 0xFF;
            magic >>= 8;

            if (magic != 0x07_56_44)
            {
                throw new InvalidDataException($"Unknown magic header: {magic:X}");
            }

            if (version < 39 || version > 42)
            {
                throw new InvalidDataException($"Unknown magic version: {version}");
            }

            Universe = (EUniverse)reader.ReadUInt32();

            if (version >= 42)
            {
                ReadShard(reader);
                return;
            }

            var options = new KVSerializerOptions();

            if (version >= 41)
            {
                var stringTableOffset = reader.ReadInt64();
                var offset = reader.BaseStream.Position;
                reader.BaseStream.Position = stringTableOffset;
                var stringCount = reader.ReadUInt32();
                options.StringTable = ReadStringTable(reader.BaseStream, stringCount);
                reader.BaseStream.Position = offset;
            }

            var deserializer = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary);

            do
            {
                var appid = reader.ReadUInt32();

                if (appid == 0)
                {
                    break;
                }

                var size = reader.ReadUInt32(); // size until end of Data
                var end = reader.BaseStream.Position + size;

                var app = new App
                {
                    AppID = appid,
                    InfoState = reader.ReadUInt32(),
                    LastUpdated = DateTimeFromUnixTime(reader.ReadUInt32()),
                    Token = reader.ReadUInt64(),
                    Hash = new ReadOnlyCollection<byte>(reader.ReadBytes(20)),
                    ChangeNumber = reader.ReadUInt32(),
                };

                if (version >= 40)
                {
                    app.BinaryDataHash = new ReadOnlyCollection<byte>(reader.ReadBytes(20));
                }

                app.Data = deserializer.Deserialize(input, options);

                if (reader.BaseStream.Position != end)
                {
                    throw new InvalidDataException();
                }

                Apps.Add(app);
            }
            while (true);
        }

        /// <summary>
        /// Reads a shard file positioned after the magic and universe.
        /// </summary>
        private void ReadShard(BinaryReader reader)
        {
            var input = reader.BaseStream;
            var deserializer = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary);

            reader.ReadUInt32(); // shard index
            reader.ReadUInt32(); // shard count
            var appCount = reader.ReadUInt32();
            var indexSize = reader.ReadUInt32();
            var stringCount = reader.ReadUInt32();
            var stringTableSize = reader.ReadUInt32();
            reader.ReadUInt32(); // data size
            reader.ReadUInt32(); // crc32 of index and string table
            reader.ReadUInt32(); // crc32 of header

            var indexOffset = input.Position;
            var stringTableOffset = indexOffset + indexSize;
            var dataStart = stringTableOffset + stringTableSize;

            input.Position = stringTableOffset;

            var options = new KVSerializerOptions
            {
                StringTable = ReadStringTable(input, stringCount),
            };

            input.Position = indexOffset;

            for (var i = 0; i < appCount; i++)
            {
                var appid = reader.ReadUInt32();
                var dataOffset = reader.ReadUInt32();
                var dataSize = reader.ReadUInt32();
                var summarySize = reader.ReadUInt32();
                var nextEntry = input.Position + summarySize;

                var app = new App
                {
                    AppID = appid,
                    ChangeNumber = reader.ReadUInt32(),
                    LastUpdated = DateTimeFromUnixTime(reader.ReadUInt32()),
                    Token = reader.ReadUInt64(),
                    InfoState = reader.ReadBoolean() ? 1u : 2u, // 1 = prerelease, 2 = normal
                    Hash = new ReadOnlyCollection<byte>(reader.ReadBytes(20)),
                };

                input.Position = dataStart + dataOffset;
                var end = input.Position + dataSize;

                app.BinaryDataHash = new ReadOnlyCollection<byte>(reader.ReadBytes(20));
                app.Data = deserializer.Deserialize(input, options);

                if (input.Position != end)
                {
                    throw new InvalidDataException();
                }

                // Skip summary values derived from the binary VDF
                input.Position = nextEntry;

                Apps.Add(app);
            }
        }

        private static StringTable ReadStringTable(Stream stream, uint stringCount)
        {
            var stringPool = new string[stringCount];

            for (var i = 0; i < stringCount; i++)
            {
                stringPool[i] = ReadNullTermUtf8String(stream);
            }

            return new(stringPool);
        }

        private static DateTime DateTimeFromUnixTime(uint unixTime)
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixTime);
        }

        private static string ReadNullTermUtf8String(Stream stream)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(32);

            try
            {
                var position = 0;

                do
                {
                    var b = stream.ReadByte();

                    if (b <= 0) // null byte or stream ended
                    {
                        break;
                    }

                    if (position >= buffer.Length)
                    {
                        var newBuffer = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, newBuffer, 0, buffer.Length);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = newBuffer;
                    }

                    buffer[position++] = (byte)b;
                }
                while (true);

                return Encoding.UTF8.GetString(buffer[..position]);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
