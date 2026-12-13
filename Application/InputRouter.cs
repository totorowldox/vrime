using System;
using Vrime.Rime;

namespace Vrime
{
    /// <summary>Input state of the Rime engine, sampled before a key is processed.</summary>
    internal enum InputMode
    {
        /// <summary>No preedit; the message buffer is being edited.</summary>
        Editing,
        /// <summary>Rime has a preedit.</summary>
        Composing,
        /// <summary>Rime's switcher menu is open.</summary>
        Switching,
    }

    internal delegate bool ProcessKey(int keysym, int mask, out string commit);

    /// <summary>Routes one key event between Rime and the message buffer according to <see cref="InputMode"/>.</summary>
    internal sealed class InputRouter
    {
        private const int PassthroughBlockMask = RimeKeys.ReleaseMask | RimeKeys.ControlMask | RimeKeys.AltMask;

        private readonly MessageBuffer _buffer;
        private readonly ProcessKey _processKey;
        private readonly Action _send;
        private readonly Action _clear;

        public InputRouter(MessageBuffer buffer, ProcessKey processKey, Action send, Action clear)
        {
            _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
            _processKey = processKey ?? throw new ArgumentNullException(nameof(processKey));
            _send = send ?? throw new ArgumentNullException(nameof(send));
            _clear = clear ?? throw new ArgumentNullException(nameof(clear));
        }

        public void Handle(int keysym, int mask, InputMode mode)
        {
            bool editing = mode == InputMode.Editing;
            if (mask == 0 && editing && Edit(keysym)) return;

            var handled = _processKey(keysym, mask, out var commit);
            if (commit != null) _buffer.Insert(commit);
            if (handled || (mask & PassthroughBlockMask) != 0) return;

            // A schema can commit text and pass the punctuation that ended it through.
            if (mode == InputMode.Switching) return;
            if (RimeKeys.IsPrintableAscii(keysym))
            {
                _buffer.Insert(((char)keysym).ToString());
                return;
            }
            if (!editing) return;
            switch (keysym)
            {
                case RimeKeys.BackSpace:
                case RimeKeys.Delete:
                    Edit(keysym);
                    break;
                case RimeKeys.Return:
                    _send();
                    break;
                case RimeKeys.Escape:
                    _clear();
                    break;
            }
        }

        private bool Edit(int keysym)
        {
            switch (keysym)
            {
                case RimeKeys.Home: _buffer.Home(); break;
                case RimeKeys.End: _buffer.End(); break;
                case RimeKeys.Left: _buffer.MoveLeft(); break;
                case RimeKeys.Right: _buffer.MoveRight(); break;
                case RimeKeys.BackSpace: _buffer.Backspace(); break;
                case RimeKeys.Delete: _buffer.Delete(); break;
                default: return false;
            }
            return true;
        }
    }
}
