using Vrime.Output;
using Vrime.Rime;
using Vrime.Keyboard;

namespace Vrime
{
    internal interface IClipboard
    {
        bool TryWrite(string text);
        bool TryRead(out string text);
    }

    internal enum EditorNotice
    {
        None, SwitcherUnavailable, NothingToCopy, Copied, ClipboardUnavailable,
        FinishComposing, EmptyClipboard, PasteTooLong, Pasted, TypingFailed
    }

    internal sealed class ChatSession : IKeyboardHost
    {
        private readonly MessageBuffer _buffer = new();
        private readonly InputRouter _input;
        private readonly RimeEngine _engine;
        private readonly IClipboard _clipboard;
        private ChatboxService _chatbox;
        private bool _notify;
        private string _connectionError;
        private EditorNotice _notice;
        private SendResult _sendResult = SendResult.Ready;
        private int _sentLength;

        internal string Message => _buffer.Text;
        public int Caret => _buffer.Caret;
        public int MessageLength => _buffer.Length;
        public bool IsComposing => Snapshot.IsComposing;
        public bool InSwitcher => Snapshot.InSwitcher;
        public int SnapshotVersion => Snapshot.Version;
        internal RimeSnapshot Snapshot => _engine.Snapshot;
        internal RimeEngineState EngineState => _engine.State;
        internal string EngineStatusText => Ui.EngineStatus(_engine);
        internal KeyLegends Legends { get; private set; }
        public bool CanSend => _chatbox?.Availability(MessageLength) == SendResult.Ready;
        public bool CanPaste => Mode == InputMode.Editing;
        internal string OutputStatus => _notice != EditorNotice.None ? Ui.Notice(_notice) :
            Ui.SendStatus(_sendResult, _sentLength, _connectionError);

        private InputMode Mode => Snapshot.InSwitcher ? InputMode.Switching :
            Snapshot.IsComposing ? InputMode.Composing : InputMode.Editing;

        /// <summary>Increments whenever anything a view displays may have changed.</summary>
        public int Revision { get; private set; }

        private RimeEngineState _lastEngineState;
        private string _lastEngineNote;

        internal ChatSession(RimeEngine engine, IClipboard clipboard)
        {
            _engine = engine;
            _clipboard = clipboard;
            _input = new InputRouter(_buffer, engine.ProcessKey, SendMessage, ClearMessage);
        }

        internal void Configure(ChatboxService chatbox, bool notify, KeyLegends legends, string error = null)
        {
            if (chatbox != _chatbox || error != null)
            {
                _notice = EditorNotice.None;
                _sendResult = chatbox == null ? SendResult.Disconnected : SendResult.Ready;
            }
            _connectionError = error;
            _chatbox = chatbox;
            _notify = notify;
            Legends = legends;
            Revision++;
        }

        public void Tick()
        {
            _engine.Tick();
            var note = EngineStatusText;
            if (EngineState != _lastEngineState || note != _lastEngineNote)
            {
                _lastEngineState = EngineState;
                _lastEngineNote = note;
                Revision++;
            }
            if (_chatbox == null) return;
            bool sent = _chatbox.SetTyping(MessageLength > 0 || Mode == InputMode.Composing);
            if (!sent && _notice != EditorNotice.TypingFailed && _sendResult != SendResult.NetworkError)
                Show(EditorNotice.TypingFailed);
            else if (sent && _notice == EditorNotice.TypingFailed)
                Show(EditorNotice.None);
        }

        public void OpenSwitcher()
        {
            if (Mode != InputMode.Editing) { Show(EditorNotice.FinishComposing); return; }
            bool opened = _engine.OpenSwitcher(out var commit);
            if (commit != null) _buffer.Insert(commit);
            Show(opened ? EditorNotice.None : EditorNotice.SwitcherUnavailable);
        }

        /// <summary>Feeds one key event (X11 keysym + Rime modifier mask).</summary>
        public void HandleKey(int keysym, int mask)
        {
            Revision++;
            _input.Handle(keysym, mask, Mode);
        }

        public bool Backspace()
        {
            int length = MessageLength;
            string preedit = Snapshot.Preedit;
            HandleKey(RimeKeys.BackSpace, 0);
            // Rime can reformat the remaining syllables rather than simply shortening the preedit.
            return MessageLength < length || Snapshot.Preedit != preedit;
        }

        /// <param name="index">Zero-based index on the current candidate page.</param>
        public void SelectCandidate(int index)
        {
            Revision++;
            if (_engine.SelectCandidate(index, out var commit) && commit != null)
                _buffer.Insert(commit);
        }

        public void CopyMessage()
        {
            if (MessageLength == 0) { Show(EditorNotice.NothingToCopy); return; }
            Show(_clipboard.TryWrite(Message) ? EditorNotice.Copied : EditorNotice.ClipboardUnavailable);
        }

        public void PasteMessage()
        {
            if (!CanPaste) { Show(EditorNotice.FinishComposing); return; }
            if (!_clipboard.TryRead(out var text)) { Show(EditorNotice.ClipboardUnavailable); return; }
            if (text.Length == 0) { Show(EditorNotice.EmptyClipboard); return; }
            text = text.ReplaceLineEndings(" ").Replace('\t', ' ');
            if (text.Length > ChatboxService.MaxLength - MessageLength)
            {
                Show(EditorNotice.PasteTooLong);
                return;
            }
            _buffer.Insert(text);
            Show(EditorNotice.Pasted);
        }

        public void SendMessage()
        {
            Revision++;
            _notice = EditorNotice.None;
            _sentLength = MessageLength;
            _sendResult = _chatbox?.Send(Message, _notify) ?? SendResult.Disconnected;
            if (_sendResult == SendResult.Sent) _buffer.Clear();
        }

        public void ClearMessage()
        {
            Revision++;
            _engine.ClearComposition();
            _buffer.Clear();
        }

        /// <summary>Switches between Chinese and ASCII input, like tapping Shift in Weasel.</summary>
        public void ToggleAsciiMode()
        {
            Revision++;
            _engine.SetOption("ascii_mode", !Snapshot.IsAsciiMode);
        }

        private void Show(EditorNotice notice)
        {
            _notice = notice;
            _sendResult = _chatbox == null ? SendResult.Disconnected : SendResult.Ready;
            Revision++;
        }

        public void PlaceCaret(int index)
        {
            if (Mode != InputMode.Editing) return;
            _buffer.PlaceCaret(index);
            Revision++;
        }
    }
}
