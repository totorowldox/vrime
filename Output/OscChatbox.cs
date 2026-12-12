using System;
using System.Buffers;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace Vrime.Output
{
    /// <summary>Sends text to the VRChat chatbox over OSC (UDP, VRChat listens on 9000 by default).</summary>
    public sealed class OscChatbox : IDisposable
    {
        /// <summary>VRChat truncates chatbox messages beyond this many characters.</summary>
        public const int MaxLength = 144;

        private readonly UdpClient _udp;
        private readonly Stopwatch _sinceLastSend = new Stopwatch();
        private bool? _typing;

        /// <summary>Minimum seconds between messages; VRChat drops chatbox messages sent too quickly.</summary>
        private float MinSendInterval { get; }

        public OscChatbox(string host, int port, float minSendInterval)
        {
            _udp = new UdpClient();
            _udp.Connect(host, port);
            MinSendInterval = minSendInterval;
        }

        public bool CanSendNow => !_sinceLastSend.IsRunning || _sinceLastSend.Elapsed.TotalSeconds >= MinSendInterval;

        /// <summary>Posts a message directly (bypassing VRChat's keyboard).</summary>
        /// <returns>False if throttled or the text is empty/too long; nothing is sent then.</returns>
        public bool Send(string text, bool notifySound)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxLength || !CanSendNow) return false;
            SendPacketZero("/chatbox/input", text, true, notifySound);
            _sinceLastSend.Restart();
            return true;
        }

        /// <summary>Toggles the "typing..." bubble; only transmits on change.</summary>
        public void SetTyping(bool typing)
        {
            if (_typing == typing) return;
            _typing = typing;
            SendPacketZero("/chatbox/typing", null, typing, null);
        }

        public void Dispose()
        {
            if (_typing == true)
            {
                try { SendPacketZero("/chatbox/typing", null, false, null); }
                catch (SocketException) { }
            }
            _udp.Dispose();
        }

        // OSC 1.0: padded address, padded type tag string, then arguments.
        // Bools are encoded purely as T/F type tags with no argument bytes.
        // Zero GC with absolutely 0 meaning lmao
        private void SendPacketZero(string address, string text, bool b1, bool? b2)
        {
            var addrLen = GetPaddedLength(address, Encoding.ASCII);
            var textLen = text != null ? GetPaddedLength(text, Encoding.UTF8) : 0;
            const int tagsLen = 8;
            var totalMaxLen = addrLen + textLen + tagsLen;
            var buffer = ArrayPool<byte>.Shared.Rent(totalMaxLen);

            try
            {
                var offset = WritePaddedString(buffer, 0, address, Encoding.ASCII);
                
                buffer[offset++] = (byte)',';
                if (text != null) buffer[offset++] = (byte)'s';
                buffer[offset++] = (byte)(b1 ? 'T' : 'F');
                if (b2.HasValue) buffer[offset++] = (byte)(b2.Value ? 'T' : 'F');
                var tagPad = 4 - (offset % 4);
                for (var i = 0; i < tagPad; i++) buffer[offset + i] = 0;
                offset += tagPad;

                if (text != null)
                    offset += WritePaddedString(buffer, offset, text, Encoding.UTF8);

                _udp.Send(buffer, offset);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
            return;
            int GetPaddedLength(string str, Encoding encoding) =>  ((encoding.GetByteCount(str)) & ~3) + 4;
        }
        
        private static int WritePaddedString(byte[] buffer, int offset, string str, Encoding encoding)
        {
            var bytesWritten = encoding.GetBytes(str, 0, str.Length, buffer, offset);
            var pad = 4 - (bytesWritten % 4);
            for (var i = 0; i < pad; i++) buffer[offset + bytesWritten + i] = 0;
            return bytesWritten + pad;
        }
    }
}
