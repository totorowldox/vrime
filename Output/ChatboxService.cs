using System;
using System.Diagnostics;
using System.Net.Sockets;

namespace Vrime.Output
{
    /// <summary>Outcome of querying or attempting a chatbox send.</summary>
    public enum SendResult
    {
        /// <summary>(Availability) A message of this length would be sent now.</summary>
        Ready,
        /// <summary>(Send) The message was transmitted.</summary>
        Sent,
        /// <summary>Nothing to send.</summary>
        Empty,
        /// <summary>Longer than <see cref="ChatboxService.MaxLength"/>; VRChat would truncate it.</summary>
        TooLong,
        /// <summary>Sent too soon after the previous message; retry once the interval has passed.</summary>
        Throttled,
        /// <summary>The service is disposed.</summary>
        Disconnected,
        /// <summary>The socket failed; nothing was sent. Retries are suppressed for <see cref="ChatboxService.RetryInterval"/> seconds.</summary>
        NetworkError,
    }

    /// <summary>
    /// VRChat chatbox over OSC/UDP. Owns availability, the send throttle and the "typing..." state;
    /// encoding and the socket live in <see cref="OscChatbox"/>. Not thread-safe.
    /// A failed send never consumes the throttle or updates the typing cache, so callers keep their draft
    /// and the next attempt after <see cref="RetryInterval"/> starts from accurate state.
    /// </summary>
    public sealed class ChatboxService : IDisposable
    {
        /// <summary>VRChat truncates chatbox messages beyond this many characters.</summary>
        public const int MaxLength = 144;

        /// <summary>Seconds to wait after a socket failure before touching the network again.</summary>
        internal const double RetryInterval = 1.0;

        private readonly OscChatbox _osc;
        private readonly Func<double> _clock;
        private bool _hasSent;
        private double _lastSend;
        private double _retryAt = double.NegativeInfinity;
        private bool? _typing;
        private bool _disposed;

        /// <summary>Minimum seconds between messages; VRChat drops chatbox messages sent too quickly.</summary>
        public float MinSendInterval { get; set; }

        /// <exception cref="SocketException">The host could not be resolved.</exception>
        public ChatboxService(string host, int port, float minSendInterval)
            : this(new UdpDatagramSender(host, port), minSendInterval, SystemClock)
        {
        }

        internal ChatboxService(IDatagramSender sender, float minSendInterval, Func<double> clock)
        {
            _osc = new OscChatbox(sender);
            _clock = clock;
            MinSendInterval = minSendInterval;
        }

        private static readonly Func<double> SystemClock = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>Whether a message of <paramref name="length"/> chars could be sent right now. Never touches the network.</summary>
        public SendResult Availability(int length) => Check(length, _clock());

        /// <summary>Posts a message directly (bypassing VRChat's keyboard). Returns <see cref="SendResult.Sent"/> or why nothing was sent.</summary>
        public SendResult Send(string text, bool notify)
        {
            var now = _clock();
            var result = Check(text?.Length ?? 0, now);
            if (result != SendResult.Ready) return result;

            try { _osc.SendInput(text, notify); }
            catch (SocketException)
            {
                _retryAt = now + RetryInterval;
                return SendResult.NetworkError;
            }

            _hasSent = true;
            _lastSend = now;
            return SendResult.Sent;
        }

        /// <summary>Toggles the "typing..." bubble; only transmits on change.</summary>
        /// <returns>False if the network failed (or the service is disposed); the state is then unchanged and retried after <see cref="RetryInterval"/>.</returns>
        public bool SetTyping(bool typing)
        {
            if (_disposed) return false;
            if (_typing == typing) return true;

            var now = _clock();
            if (now < _retryAt) return false;

            try { _osc.SendTyping(typing); }
            catch (SocketException)
            {
                _retryAt = now + RetryInterval;
                return false;
            }

            _typing = typing;
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_typing == true)
            {
                try { _osc.SendTyping(false); }
                catch (SocketException) { }
            }
            _osc.Dispose();
        }

        private SendResult Check(int length, double now)
        {
            if (_disposed) return SendResult.Disconnected;
            if (length <= 0) return SendResult.Empty;
            if (length > MaxLength) return SendResult.TooLong;
            if (now < _retryAt) return SendResult.NetworkError;
            // Written so that a NaN interval never throttles.
            if (_hasSent && now - _lastSend < MinSendInterval) return SendResult.Throttled;
            return SendResult.Ready;
        }
    }
}
