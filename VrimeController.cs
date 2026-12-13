using System.IO;
using System.Globalization;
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
        internal static readonly string Version = typeof(VrimeController).Assembly.GetName().Version.ToString(3);

        private string _message = "";
        internal int Caret { get; private set; }
        private OscChatbox _chatbox;

        public RimeEngine Engine { get; private set; }
        public string Message => _message;
        public int MessageLength => _message.Length;
        public string OutputStatus { get; private set; } = "";
        public bool CanSend => _message.Length is > 0 and <= OscChatbox.MaxLength && _chatbox?.CanSendNow == true;
        private static string ClipboardError => Ui.T("Clipboard unavailable; try again", "剪贴板不可用，请重试", "剪貼簿無法使用，請再試一次");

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
            try
            {
                Current = Settings.Load();
                Ui.SetLanguage(Current.Language);
                _chatbox = new OscChatbox(Current.Host, Current.Port, Current.Interval);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
                or FormatException or SocketException)
            {
                OutputStatus = Ui.T("OSC disabled. Check Settings: ", "OSC 已停用，请检查设置：", "OSC 已停用，請檢查設定：") + e.Message;
            }
            Engine.Start(userDir, logDir);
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
            }
            Ui.SetLanguage(next.Language);
            if (replacement != null || next.Language != Current.Language || next.Legends != Current.Legends)
            {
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
            _chatbox?.SetTyping(_message.Length > 0 || (Engine.Snapshot.IsComposing && !Engine.Snapshot.InSwitcher));
        }

        public void Dispose()
        {
            Engine?.Dispose();
            _chatbox?.Dispose();
        }

        internal void OpenSwitcher()
        {
            Revision++;
            OutputStatus = Engine.OpenSwitcher() ? "" : Ui.T("Enable F4 or Ctrl+` in Rime’s switcher hotkeys.",
                "请在 Rime 方案选单快捷键中启用 F4 或 Ctrl+`。", "請在 Rime 方案選單快捷鍵中啟用 F4 或 Ctrl+`。");
        }

        /// <summary>Feeds one key event (X11 keysym + Rime modifier mask).</summary>
        public void HandleKey(int keysym, int mask)
        {
            Revision++;
            bool switching = Engine.Snapshot.InSwitcher;
            bool composing = switching || Engine.Snapshot.IsComposing;
            if (mask == 0 && !composing && EditMessage(keysym)) return;
            var handled = Engine.ProcessKey(keysym, mask, out var commit);
            if (commit != null) Insert(commit);
            if (switching || handled || (mask & (RimeKeys.ReleaseMask | RimeKeys.ControlMask | RimeKeys.AltMask)) != 0) return;

            // Navigation during composition belongs to Rime even at a preedit boundary.
            switch (keysym)
            {
                case RimeKeys.BackSpace when !composing:
                case RimeKeys.Delete when !composing:
                    EditMessage(keysym);
                    break;
                case RimeKeys.Return:
                    SendMessageToChatbox();
                    break;
                case RimeKeys.Escape:
                    ClearMessage();
                    break;
                default:
                    if (RimeKeys.IsPrintableAscii(keysym)) Insert(((char)keysym).ToString());
                    break;
            }
        }

        /// <param name="index">Zero-based index on the current candidate page.</param>
        public void SelectCandidate(int index)
        {
            Revision++;
            if (Engine.SelectCandidate(index, out var commit) && commit != null)
                Insert(commit);
        }

        internal void CopyMessage()
        {
            Revision++;
            if (_message.Length == 0)
            {
                OutputStatus = Ui.T("Nothing to copy", "没有可复制的内容", "沒有可複製的內容");
                return;
            }
            try
            {
                Clipboard.SetText(Message);
                OutputStatus = Ui.T("Message copied", "已复制消息", "已複製訊息");
            }
            catch (ExternalException) { OutputStatus = ClipboardError; }
        }

        internal void PasteMessage()
        {
            Revision++;
            if (Engine.Snapshot.IsComposing || Engine.Snapshot.InSwitcher)
            {
                OutputStatus = Ui.T("Finish composing before pasting", "请先完成输入再粘贴", "請先完成輸入再貼上");
                return;
            }
            string text;
            try { text = Clipboard.GetText(); }
            catch (ExternalException)
            {
                OutputStatus = ClipboardError;
                return;
            }
            if (text.Length == 0)
            {
                OutputStatus = Ui.T("No text on clipboard", "剪贴板中没有文本", "剪貼簿中沒有文字");
                return;
            }
            text = text.ReplaceLineEndings(" ").Replace('\t', ' ');
            if (text.Length > OscChatbox.MaxLength - _message.Length)
            {
                OutputStatus = string.Format(Ui.T("Paste would exceed {0} characters", "粘贴后将超过 {0} 个字符", "貼上後將超過 {0} 個字元"), OscChatbox.MaxLength);
                return;
            }
            Insert(text);
            OutputStatus = Ui.T("Text pasted", "已粘贴", "已貼上");
        }

        public void SendMessageToChatbox()
        {
            Revision++;
            if (_message.Length == 0) return;
            if (_message.Length > OscChatbox.MaxLength)
            {
                OutputStatus = Ui.T("Too long: ", "消息过长：", "訊息過長：") + $"{_message.Length}/{OscChatbox.MaxLength}";
                return;
            }
            if (_chatbox == null) return;
            if (!_chatbox.Send(_message, Current.Notify))
            {
                OutputStatus = Ui.T("Throttled, try again in a moment", "发送过快，请稍后重试", "傳送太快，請稍後再試");
                return;
            }
            OutputStatus = string.Format(Ui.T("Sent {0} chars", "已发送 {0} 个字符", "已傳送 {0} 個字元"), _message.Length);
            ResetMessage();
        }

        public void ClearMessage()
        {
            Revision++;
            Engine.ClearComposition();
            ResetMessage();
        }

        /// <summary>Switches between Chinese and ASCII input, like tapping Shift in Weasel.</summary>
        public void ToggleAsciiMode()
        {
            Revision++;
            Engine.SetOption("ascii_mode", !Engine.Snapshot.IsAsciiMode);
        }

        private void ResetMessage()
        {
            _message = "";
            Caret = 0;
        }

        private void Insert(string text)
        {
            _message = _message.Insert(Caret, text);
            Caret = BoundaryAtOrAfter(Caret + text.Length);
        }

        internal void PlaceCaret(int index)
        {
            if (Engine.Snapshot.IsComposing) return;
            Caret = BoundaryAtOrAfter(Math.Clamp(index, 0, _message.Length));
            Revision++;
        }

        // Rime commits and clipboard text may join adjacent graphemes (combining marks, ZWJ).
        private int BoundaryAtOrAfter(int index)
        {
            if (index == _message.Length) return index;
            int offset = 0;
            while (offset < index) offset += StringInfo.GetNextTextElementLength(_message, offset);
            return offset;
        }

        private bool EditMessage(int key)
        {
            switch (key)
            {
                case RimeKeys.Home: Caret = 0; break;
                case RimeKeys.End: Caret = _message.Length; break;
                case RimeKeys.Left:
                case RimeKeys.BackSpace:
                    if (Caret == 0) break;
                    int previous = 0;
                    while (true)
                    {
                        int next = previous + StringInfo.GetNextTextElementLength(_message, previous);
                        if (next >= Caret) break;
                        previous = next;
                    }
                    if (key == RimeKeys.BackSpace) _message = _message.Remove(previous, Caret - previous);
                    Caret = BoundaryAtOrAfter(previous);
                    break;
                case RimeKeys.Right:
                case RimeKeys.Delete:
                    if (Caret == _message.Length) break;
                    int length = StringInfo.GetNextTextElementLength(_message, Caret);
                    if (key == RimeKeys.Right) Caret += length;
                    else
                    {
                        _message = _message.Remove(Caret, length);
                        Caret = BoundaryAtOrAfter(Caret);
                    }
                    break;
                default: return false;
            }
            return true;
        }
    }
}
