using System.Collections.Generic;
using Vrime.Rime;

namespace Vrime.Keyboard
{
    internal enum KeyKind
    {
        Char,
        Keysym,
        Shift,
        CapsLock,
        AsciiToggle,
        /// <summary>Opens Rime's schema switcher through the engine; no keysym is synthesized.</summary>
        Switcher,
        Send,
        Clear,
        Hide,
        Copy,
        Paste,
    }

    internal sealed class KeyDef
    {
        public KeyKind Kind;
        public string Label;
        public char Char;
        public char ShiftChar;
        public int Keysym;
        /// <summary>Width in standard key units.</summary>
        public float Width = 1f;
    }

    /// <summary>US ANSI rows with a custom chatbox bottom row.</summary>
    internal static class KeyboardLayout
    {
        public const float RowUnits = 15f;

        internal static readonly KeyDef CopyKey = Special(KeyKind.Copy, "Copy", 1f);
        internal static readonly KeyDef PasteKey = Special(KeyKind.Paste, "Paste", 1f);
        internal static readonly KeyDef DeleteKey = Sym("Del", RimeKeys.Delete, 1f);

        public static readonly IReadOnlyList<IReadOnlyList<KeyDef>> Rows = new[]
        {
            Row(Chars("`1234567890-=", "~!@#$%^&*()_+"), new[] { Sym("⌫", RimeKeys.BackSpace, 2f) }),
            Row(new[] { Sym("Tab", RimeKeys.Tab, 1.5f) }, Chars("qwertyuiop[]", "QWERTYUIOP{}"),
                new[] { new KeyDef { Kind = KeyKind.Char, Char = '\\', ShiftChar = '|', Width = 1.5f } }),
            Row(new[] { Special(KeyKind.CapsLock, "Caps", 1.75f) }, Chars("asdfghjkl;'", "ASDFGHJKL:\""),
                new[] { Sym("⏎", RimeKeys.Return, 2.25f) }),
            Row(new[] { Special(KeyKind.Shift, "⇧", 2.25f) }, Chars("zxcvbnm,./", "ZXCVBNM<>?"),
                new[] { Special(KeyKind.Shift, "⇧", 2.75f) }),
            Row(new[]
            {
                Special(KeyKind.AsciiToggle, "中", 1.5f),
                Sym("←", RimeKeys.Left, 1f),
                Sym("→", RimeKeys.Right, 1f),
                Special(KeyKind.Switcher, "Rime", 1.5f),
                Sym("", RimeKeys.Space, 4.5f),
                Special(KeyKind.Clear, "Clear", 1.5f),
                Special(KeyKind.Send, "Send", 2f),
                Special(KeyKind.Hide, "Hide", 2f),
            }),
        };

        private static KeyDef[] Chars(string normal, string shifted)
        {
            var keys = new KeyDef[normal.Length];
            for (var i = 0; i < normal.Length; i++)
                keys[i] = new KeyDef { Kind = KeyKind.Char, Char = normal[i], ShiftChar = shifted[i] };
            return keys;
        }

        private static KeyDef Sym(string label, int keysym, float width) =>
            new KeyDef { Kind = KeyKind.Keysym, Label = label, Keysym = keysym, Width = width };

        private static KeyDef Special(KeyKind kind, string label, float width) =>
            new KeyDef { Kind = kind, Label = label, Width = width };

        private static IReadOnlyList<KeyDef> Row(params KeyDef[][] parts)
        {
            var row = new List<KeyDef>();
            foreach (var part in parts) row.AddRange(part);
            return row;
        }
    }
}
