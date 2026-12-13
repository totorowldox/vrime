using System;
using System.Globalization;

namespace Vrime
{
    /// <summary>
    /// The message being composed: text plus a caret that always sits on a grapheme boundary.
    /// Independent of WPF and Rime.
    /// </summary>
    internal sealed class MessageBuffer
    {
        private string _text = "";

        public string Text => _text;
        public int Caret { get; private set; }
        public int Length => _text.Length;

        /// <summary>Inserts at the caret and leaves the caret after the text (snapped past any joined grapheme).</summary>
        public void Insert(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            _text = _text.Insert(Caret, text);
            Caret = BoundaryAtOrAfter(Caret + text.Length);
        }

        public void Clear()
        {
            _text = "";
            Caret = 0;
        }

        /// <summary>Moves the caret to <paramref name="index"/> (clamped), snapped forward to a grapheme boundary.</summary>
        public void PlaceCaret(int index) => Caret = BoundaryAtOrAfter(Math.Clamp(index, 0, _text.Length));

        public void Home() => Caret = 0;

        public void End() => Caret = _text.Length;

        public void MoveLeft() => Caret = PreviousBoundary();

        public void MoveRight()
        {
            if (Caret < _text.Length) Caret += StringInfo.GetNextTextElementLength(_text, Caret);
        }

        /// <summary>Removes the grapheme before the caret.</summary>
        public void Backspace()
        {
            int previous = PreviousBoundary();
            if (previous == Caret) return;
            _text = _text.Remove(previous, Caret - previous);
            Caret = BoundaryAtOrAfter(previous);
        }

        /// <summary>Removes the grapheme after the caret.</summary>
        public void Delete()
        {
            if (Caret == _text.Length) return;
            _text = _text.Remove(Caret, StringInfo.GetNextTextElementLength(_text, Caret));
            Caret = BoundaryAtOrAfter(Caret);
        }

        private int PreviousBoundary()
        {
            if (Caret == 0) return 0;
            int previous = 0;
            while (true)
            {
                int next = previous + StringInfo.GetNextTextElementLength(_text, previous);
                if (next >= Caret) return previous;
                previous = next;
            }
        }

        // Rime commits and clipboard text may join adjacent graphemes (combining marks, ZWJ).
        private int BoundaryAtOrAfter(int index)
        {
            if (index >= _text.Length) return _text.Length;
            int offset = 0;
            while (offset < index) offset += StringInfo.GetNextTextElementLength(_text, offset);
            return offset;
        }
    }
}
