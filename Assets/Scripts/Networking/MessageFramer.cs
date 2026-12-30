using System;
using System.Collections.Generic;
using System.Text;

namespace Playcards4all.Networking
{
    // Simple 4-byte little-endian length prefix framing for TCP/NWConnection byte streams.
    public sealed class MessageFramer
    {
        public const int HeaderSize = 4;
        public const int MaxMessageBytes = 1024 * 1024; // 1 MB safety guard against corrupt frames.

        private readonly List<byte> _buffer = new List<byte>();

        public static byte[] Encode(string utf8Json)
        {
            if (utf8Json == null)
            {
                throw new ArgumentNullException(nameof(utf8Json));
            }

            byte[] payload = Encoding.UTF8.GetBytes(utf8Json);
            if (payload.Length > MaxMessageBytes)
            {
                throw new InvalidOperationException($"Message exceeds max frame size ({payload.Length} bytes).");
            }

            var frame = new byte[HeaderSize + payload.Length];
            WriteInt32LittleEndian(frame, 0, payload.Length);
            Buffer.BlockCopy(payload, 0, frame, HeaderSize, payload.Length);
            return frame;
        }

        public List<string> AppendAndExtract(byte[] chunk, int offset, int count)
        {
            var messages = new List<string>();
            if (chunk == null || count <= 0)
            {
                return messages;
            }

            for (int i = 0; i < count; i++)
            {
                _buffer.Add(chunk[offset + i]);
            }

            int readOffset = 0;
            while (_buffer.Count - readOffset >= HeaderSize)
            {
                int payloadLength = ReadInt32LittleEndian(_buffer, readOffset);
                if (payloadLength < 0 || payloadLength > MaxMessageBytes)
                {
                    _buffer.Clear();
                    throw new InvalidOperationException($"Invalid frame length received: {payloadLength}.");
                }

                if (_buffer.Count - readOffset < HeaderSize + payloadLength)
                {
                    break;
                }

                byte[] payload = new byte[payloadLength];
                for (int i = 0; i < payloadLength; i++)
                {
                    payload[i] = _buffer[readOffset + HeaderSize + i];
                }

                messages.Add(Encoding.UTF8.GetString(payload));
                readOffset += HeaderSize + payloadLength;
            }

            if (readOffset > 0)
            {
                _buffer.RemoveRange(0, readOffset);
            }

            return messages;
        }

        public void Reset()
        {
            _buffer.Clear();
        }

        private static void WriteInt32LittleEndian(byte[] target, int offset, int value)
        {
            target[offset] = (byte)(value & 0xFF);
            target[offset + 1] = (byte)((value >> 8) & 0xFF);
            target[offset + 2] = (byte)((value >> 16) & 0xFF);
            target[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static int ReadInt32LittleEndian(List<byte> source, int offset)
        {
            return source[offset]
                | (source[offset + 1] << 8)
                | (source[offset + 2] << 16)
                | (source[offset + 3] << 24);
        }
    }
}
