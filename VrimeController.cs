using System.IO;
using System.Text;
using System;
using Vrime.Output;
using Vrime.Rime;
using System.Net.Sockets;
using Vrime.Overlay;
using System.Runtime.InteropServices;
using System.Windows;

namespace Vrime
{
    /// <summary>
    /// Owns the Rime engine, the message being composed and the chatbox output.
    /// </summary>
    public sealed class VrimeController : IDisposable
    {
        internal Settings Current { get; private set; } = new();

        private readonly StringBuilder _message = new StringBuilder();
        private OscChatbox _chatbox;

        public RimeEngine Engine { get; private set; }
        public string Message => _message.ToString();
        public int MessageLength => _message.Length;
        public string OutputStatus { get; private set; } = "";
        public bool CanSend => _message.Length is > 0 and <= OscChatbox.MaxLength && _chatbox?.CanSendNow == true;

        /// <summary>Increments whenever anything a view displays may have changed.</summary>
        public int Revision { get; private set; }

        private RimeEngineState _lastEngineState;
        private string _lastEngineNote;

        public VrimeController()
        {
            var dataRoot = Path.Combine(Settings.DirectoryPath, "Rime");
            var logDir = Path.Combine(dataRoot, "logs");
            var userDir = Path.Combine(dataRoot, "user");
            Directory.CreateDirectory(logDir);

            Engine = new RimeEngine();
            Engine.Start(userDir, logDir);
            try
            {
                Current = Settings.Load();
                _chatbox = new OscChatbox(Current.Host, Current.Port, Current.Interval);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
                or FormatException or SocketException)
            {
                OutputStatus = $"OSC disabled. Check Settings: {e.Message}";
            }
        }

        internal void Apply(Settings next, VrOverlay overlay)
        {
            bool reconnect = _chatbox == null || next.Host != Current.Host || next.Port != Current.Port;
            var replacement = reconnect ? new OscChatbox(next.Host, next.Port, next.Interval) : null;
            try
            {
                overlay.ApplyPlacement(next.Overlay);
                next.Save();
            }
            catch
            {
                replacement?.Dispose();
                overlay.ApplyPlacement(Current.Overlay);
                throw;
            }
            if (replacement != null)
            {
                _chatbox?.Dispose();
                _chatbox = replacement;
                OutputStatus = "";
                Revision++;
            }
            _chatbox.MinSendInterval = next.Interval;
            Current = next;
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
            _chatbox?.SetTyping(_message.Length > 0 || Engine.Snapshot.IsComposing);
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

        internal void CopyMessage()
        {
            Revision++;
            if (_message.Length == 0)
            {
                OutputStatus = "Nothing to copy";
                return;
            }
            try
            {
                Clipboard.SetText(Message);
                OutputStatus = "Message copied";
            }
            catch (ExternalException) { OutputStatus = "Clipboard unavailable; try again"; }
        }

        internal void PasteMessage()
        {
            Revision++;
            if (Engine.Snapshot.IsComposing)
            {
                OutputStatus = "Finish composing before pasting";
                return;
            }
            string text;
            try { text = Clipboard.GetText(); }
            catch (ExternalException)
            {
                OutputStatus = "Clipboard unavailable; try again";
                return;
            }
            if (text.Length == 0)
            {
                OutputStatus = "No text on clipboard";
                return;
            }
            text = text.ReplaceLineEndings(" ").Replace('\t', ' ');
            if (text.Length > OscChatbox.MaxLength - _message.Length)
            {
                OutputStatus = $"Paste would exceed {OscChatbox.MaxLength} characters";
                return;
            }
            _message.Append(text);
            OutputStatus = "Text pasted";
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
            if (_chatbox == null) return;
            if (!_chatbox.Send(_message.ToString(), Current.Notify))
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
