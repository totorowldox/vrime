using System;
using System.Net.Sockets;
using System.Text;

namespace Vrime.Output
{
    /// <summary>Sends one UDP datagram. Implementations may throw <see cref="SocketException"/>.</summary>
    internal interface IDatagramSender : IDisposable
    {
        void Send(ReadOnlySpan<byte> datagram);
    }

    /// <summary>Connected UDP socket to the OSC receiver (VRChat listens on 9000 by default).</summary>
    internal sealed class UdpDatagramSender : IDatagramSender
    {
        private readonly UdpClient _udp;

        /// <exception cref="SocketException">The host could not be resolved.</exception>
        public UdpDatagramSender(string host, int port) => _udp = new UdpClient(host, port);

        public void Send(ReadOnlySpan<byte> datagram) => _udp.Send(datagram);

        public void Dispose() => _udp.Dispose();
    }

    /// <summary>
    /// OSC 1.0 encoder and transport for the VRChat chatbox endpoints. Stateless apart from the sender:
    /// availability, throttling and typing state live in <see cref="ChatboxService"/>.
    /// </summary>
    internal sealed class OscChatbox : IDisposable
    {
        private const string InputAddress = "/chatbox/input";
        private const string TypingAddress = "/chatbox/typing";

        /// <summary>Bytes of the fixed part of /chatbox/input: padded address (16) + padded ",sTT" tags (8).</summary>
        internal const int InputHeaderLength = 24;

        /// <summary>Total size of a /chatbox/typing datagram: padded address (16) + padded ",T" tags (4).</summary>
        internal const int TypingLength = 20;

        // UTF-8 needs at most three bytes per UTF-16 code unit, plus OSC padding.
        private const int MaxPacket = InputHeaderLength + 3 * ChatboxService.MaxLength + 4;

        private readonly IDatagramSender _sender;

        public OscChatbox(IDatagramSender sender) => _sender = sender;

        /// <exception cref="SocketException">Transmission failed.</exception>
        public void SendInput(string text, bool notifySound)
        {
            Span<byte> buffer = stackalloc byte[MaxPacket];
            _sender.Send(buffer[..WriteInput(buffer, text, notifySound)]);
        }

        /// <exception cref="SocketException">Transmission failed.</exception>
        public void SendTyping(bool typing)
        {
            Span<byte> buffer = stackalloc byte[TypingLength];
            _sender.Send(buffer[..WriteTyping(buffer, typing)]);
        }

        public void Dispose() => _sender.Dispose();

        // Bools are encoded purely as T/F type tags with no argument bytes.

        /// <summary>Exact datagram size of <c>/chatbox/input ,sTx text</c>.</summary>
        internal static int GetInputLength(string text) => InputHeaderLength + Padded(Encoding.UTF8.GetByteCount(text));

        /// <summary>Writes <c>/chatbox/input ,sTT|F text</c>; returns bytes written (<see cref="GetInputLength"/>).</summary>
        internal static int WriteInput(Span<byte> destination, string text, bool notifySound)
        {
            var offset = WriteString(destination, 0, InputAddress, Encoding.ASCII);
            offset += WriteTags(destination[offset..], 's', true, notifySound);
            return offset + WriteString(destination, offset, text, Encoding.UTF8);
        }

        /// <summary>Writes <c>/chatbox/typing ,T|F</c>; returns bytes written (<see cref="TypingLength"/>).</summary>
        internal static int WriteTyping(Span<byte> destination, bool typing)
        {
            var offset = WriteString(destination, 0, TypingAddress, Encoding.ASCII);
            return offset + WriteTags(destination[offset..], null, typing, null);
        }

        private static int Padded(int byteCount) => (byteCount & ~3) + 4; // always at least one NUL terminator

        private static int WriteTags(Span<byte> destination, char? stringTag, bool first, bool? second)
        {
            var n = 0;
            destination[n++] = (byte)',';
            if (stringTag.HasValue) destination[n++] = (byte)stringTag.Value;
            destination[n++] = (byte)(first ? 'T' : 'F');
            if (second.HasValue) destination[n++] = (byte)(second.Value ? 'T' : 'F');
            var padded = Padded(n);
            destination[n..padded].Clear();
            return padded;
        }

        private static int WriteString(Span<byte> destination, int offset, string value, Encoding encoding)
        {
            var written = encoding.GetBytes(value, destination[offset..]);
            var padded = Padded(written);
            destination.Slice(offset + written, padded - written).Clear();
            return padded;
        }
    }
}
