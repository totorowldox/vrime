using System.IO;
using System.Text;
using System;
using Vrime.Output;
using Vrime.Rime;

namespace Vrime
{
    /// <summary>
    /// Owns the Rime engine, the message being composed and the chatbox output.
    /// </summary>
    public sealed class VrimeController : IDisposable
    {
        private const string oscHost = "127.0.0.1";
        private const int oscPort = 9000;
        private const bool notifySound = true;
        private const float minSendInterval = 1.5f;

        private readonly StringBuilder _message = new StringBuilder();
        private OscChatbox _chatbox;

        public RimeEngine Engine { get; private set; }
        public string Message => _message.ToString();
        public int MessageLength => _message.Length;
        public string OutputStatus { get; private set; } = "";
        public bool CanSend => _message.Length is > 0 and <= OscChatbox.MaxLength && _chatbox.CanSendNow;

        /// <summary>Increments whenever anything a view displays may have changed.</summary>
        public int Revision { get; private set; }

        private RimeEngineState _lastEngineState;
        private string _lastEngineNote;

        public VrimeController()
        {
            var dataRoot = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ??
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData", "LocalLow", "DefaultCompany", "vrime", "Rime");
            var logDir = Path.Combine(dataRoot, "logs");
            var userDir = Path.Combine(dataRoot, "user");
            Directory.CreateDirectory(logDir);

            Engine = new RimeEngine();
            Engine.Start(userDir, logDir);
            _chatbox = new OscChatbox(oscHost, oscPort, minSendInterval);
        }

        public void Tick()
        {
            Engine.Tick();
            var note = Engine.Error ?? Engine.LastNotification;
            if (Engine.State != _lastEngineState || note != _lastEngineNote)
            {
                _lastEngineState = Engine.State;
                _lastEngineNote = note;
                Revision++;
            }
            _chatbox.SetTyping(_message.Length > 0 || Engine.Snapshot.IsComposing);
        }

        public void Dispose()
        {
            Engine?.Dispose();
            _chatbox?.Dispose();
        }

        /// <summary>Feeds one key event (X11 keysym + Rime modifier mask).</summary>
        public void HandleKey(int keysym, int mask)
        {
            Revision++;
            var handled = Engine.ProcessKey(keysym, mask, out var commit);
            if (commit != null) _message.Append(commit);
            if (handled || (mask & (RimeKeys.ReleaseMask | RimeKeys.ControlMask | RimeKeys.AltMask)) != 0) return;

            // Rime passed the key through (no composition, ascii mode, or not ready yet):
            // behave like a plain text field.
            switch (keysym)
            {
                case RimeKeys.BackSpace:
                    RemoveLastChar();
                    break;
                case RimeKeys.Return:
                    SendMessageToChatbox();
                    break;
                case RimeKeys.Escape:
                    ClearMessage();
                    break;
                default:
                    if (RimeKeys.IsPrintableAscii(keysym)) _message.Append((char)keysym);
                    break;
            }
        }

        /// <param name="index">Zero-based index on the current candidate page.</param>
        public void SelectCandidate(int index)
        {
            Revision++;
            if (Engine.SelectCandidate(index, out var commit) && commit != null)
                _message.Append(commit);
        }

        public void SendMessageToChatbox()
        {
            Revision++;
            if (_message.Length == 0) return;
            if (_message.Length > OscChatbox.MaxLength)
            {
                OutputStatus = $"Too long: {_message.Length}/{OscChatbox.MaxLength}";
                return;
            }
            if (!_chatbox.Send(_message.ToString(), notifySound))
            {
                OutputStatus = "Throttled, try again in a moment";
                return;
            }
            OutputStatus = $"Sent {_message.Length} chars";
            _message.Clear();
        }

        public void ClearMessage()
        {
            Revision++;
            Engine.ClearComposition();
            _message.Clear();
        }

        /// <summary>Switches between Chinese and ASCII input, like tapping Shift in Weasel.</summary>
        public void ToggleAsciiMode()
        {
            Revision++;
            Engine.SetOption("ascii_mode", !Engine.Snapshot.IsAsciiMode);
        }

        private void RemoveLastChar()
        {
            var n = _message.Length;
            if (n == 0) return;
            var remove = n >= 2 && char.IsSurrogatePair(_message[^2], _message[^1]) ? 2 : 1;
            _message.Length = n - remove;
        }
    }
}
