using Vrime.Rime;

namespace Vrime.Tests
{
    internal static class EditingTests
    {
        private const string Acute = "\u0301";
        private const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

        private sealed class Harness
        {
            public readonly MessageBuffer Buffer = new();
            public readonly InputRouter Router;
            public bool Handled;
            public string Commit;
            public int Calls, Sends, Clears;

            public Harness()
            {
                Router = new InputRouter(Buffer, Process, () => Sends++, () => Clears++);
            }

            private bool Process(int keysym, int mask, out string commit)
            {
                Calls++;
                commit = Commit;
                return Handled;
            }

            public void Key(int keysym, int mask = 0, InputMode mode = InputMode.Editing) => Router.Handle(keysym, mask, mode);
        }

        internal static void Run()
        {
            Graphemes();
            Routing();
        }

        private static MessageBuffer Buf(string text)
        {
            var b = new MessageBuffer();
            b.Insert(text);
            return b;
        }

        private static void Graphemes()
        {
            var b = Buf("a" + Family + "b");
            b.MoveLeft(); Check.Equal("a" + Family + "b", b.Text); Check.Equal(1 + Family.Length, b.Caret);
            b.MoveLeft(); Check.Equal(1, b.Caret);
            b.MoveRight(); Check.Equal(1 + Family.Length, b.Caret);
            b.MoveLeft();
            b.Delete(); Check.Equal("ab", b.Text); Check.Equal(1, b.Caret);

            b = Buf("e" + Acute + "x");
            b.PlaceCaret(1); Check.Equal(2, b.Caret);
            b.MoveRight(); Check.Equal(3, b.Caret);
            b.Backspace(); Check.Equal("e" + Acute, b.Text); Check.Equal(2, b.Caret);
            b.Backspace(); Check.Equal("", b.Text); Check.Equal(0, b.Caret);
            b.Backspace(); b.Delete(); b.MoveLeft(); b.MoveRight(); Check.Equal(0, b.Caret);

            // PlaceCaret clamps and snaps into a grapheme forward.
            b = Buf("x" + Acute + "y");
            b.PlaceCaret(1); Check.Equal(2, b.Caret);
            b.PlaceCaret(-5); Check.Equal(0, b.Caret);
            b.PlaceCaret(99); Check.Equal(3, b.Caret);

            // Insert that joins with the following grapheme leaves the caret on a boundary.
            b = Buf("a" + Acute);
            b.PlaceCaret(0);
            b.Insert("b"); Check.Equal("ba" + Acute, b.Text); Check.Equal(1, b.Caret);
            b = Buf(Acute + "z");
            b.Home();
            b.Insert("e"); Check.Equal("e" + Acute + "z", b.Text); Check.Equal(2, b.Caret);

            b.Home(); b.End(); Check.Equal(3, b.Caret);
            b.Clear(); Check.Equal("", b.Text); Check.Equal(0, b.Caret);
            Check.Throws<System.ArgumentNullException>(() => new MessageBuffer().Insert(null));
        }

        private static void Routing()
        {
            // Plain editing keys never reach Rime in Editing mode.
            var h = new Harness();
            h.Buffer.Insert("ab");
            h.Key(RimeKeys.Left); h.Key(RimeKeys.Delete);
            Check.Equal("a", h.Buffer.Text); Check.Equal(0, h.Calls);
            h.Key(RimeKeys.Home); h.Key(RimeKeys.End); h.Key(RimeKeys.Right); h.Key(RimeKeys.BackSpace);
            Check.Equal("", h.Buffer.Text); Check.Equal(0, h.Calls);

            // Editing keys with a modifier go to Rime; unhandled Shift+Backspace still edits.
            h = new Harness();
            h.Buffer.Insert("ab");
            h.Key(RimeKeys.BackSpace, RimeKeys.ShiftMask);
            Check.Equal(1, h.Calls); Check.Equal("a", h.Buffer.Text);
            h.Key(RimeKeys.Left, RimeKeys.ShiftMask);
            Check.Equal("a", h.Buffer.Text); Check.Equal(1, h.Buffer.Caret);
            h.Handled = true;
            h.Key(RimeKeys.BackSpace, RimeKeys.ShiftMask);
            Check.Equal("a", h.Buffer.Text);

            // Handled keys do nothing further; unhandled Enter/Escape/printable fall back in Editing.
            h = new Harness();
            h.Handled = true;
            h.Key(RimeKeys.Return); h.Key(RimeKeys.Escape); h.Key('x');
            Check.Equal(0, h.Sends + h.Clears); Check.Equal("", h.Buffer.Text);
            h.Handled = false;
            h.Key(RimeKeys.Return); h.Key(RimeKeys.Escape); h.Key('x');
            Check.Equal(1, h.Sends); Check.Equal(1, h.Clears); Check.Equal("x", h.Buffer.Text);
            h.Key(0xe9); Check.Equal("x", h.Buffer.Text);

            // Ctrl/Alt/Release modified unhandled keys are not text.
            foreach (var mask in new[] { RimeKeys.ControlMask, RimeKeys.AltMask, RimeKeys.ReleaseMask })
            {
                h = new Harness();
                h.Key(RimeKeys.Return, mask); h.Key(RimeKeys.Escape, mask); h.Key('x', mask);
                Check.Equal(0, h.Sends + h.Clears); Check.Equal("", h.Buffer.Text); Check.Equal(3, h.Calls);
            }
            h = new Harness();
            h.Key('X', RimeKeys.ShiftMask);
            Check.Equal("X", h.Buffer.Text);

            // Commits are inserted even when the key is unhandled or modified, in every mode.
            foreach (var mode in new[] { InputMode.Editing, InputMode.Composing, InputMode.Switching })
            {
                h = new Harness { Commit = "你好" };
                h.Key(RimeKeys.Space, RimeKeys.ControlMask, mode);
                Check.Equal("你好", h.Buffer.Text);
                h.Handled = true;
                h.Key(RimeKeys.Space, 0, mode);
                Check.Equal("你好你好", h.Buffer.Text);
            }

            // Only editing mode may fall through to editing, sending or clearing.
            foreach (var mode in new[] { InputMode.Composing, InputMode.Switching })
            {
                h = new Harness();
                h.Buffer.Insert("ab");
                h.Key(RimeKeys.Left, 0, mode); h.Key(RimeKeys.BackSpace, 0, mode); h.Key(RimeKeys.Delete, RimeKeys.ShiftMask, mode);
                Check.Equal(3, h.Calls); Check.Equal("ab", h.Buffer.Text); Check.Equal(2, h.Buffer.Caret);
                h.Key(RimeKeys.Return, 0, mode); h.Key(RimeKeys.Escape, 0, mode);
                Check.Equal(0, h.Sends + h.Clears); Check.Equal("ab", h.Buffer.Text);
                h.Commit = "字";
                h.Key('.', 0, mode);
                Check.Equal(mode == InputMode.Composing ? "ab字." : "ab字", h.Buffer.Text);
            }

            // Composing handled by Rime with a commit still lands in the buffer.
            h = new Harness { Handled = true, Commit = "字" };
            h.Key(RimeKeys.Return, 0, InputMode.Composing);
            Check.Equal("字", h.Buffer.Text); Check.Equal(0, h.Sends);
        }
    }
}
