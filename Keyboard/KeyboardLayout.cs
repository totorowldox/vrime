using System.Collections.Generic;
using Vrime.Rime;

namespace Vrime.Keyboard
{
    public enum KeyKind
    {
        Char,
        Keysym,
        Shift,
        CapsLock,
        AsciiToggle,
        Send,
        Clear,
        Hide,
        Copy,
        Paste,
    }

    public sealed class KeyDef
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
    public static class KeyboardLayout
    {
        public const float RowUnits = 15f;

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
                Sym("", RimeKeys.Space, 4f),
                Special(KeyKind.Copy, "复制", 1.5f),
                Special(KeyKind.Paste, "粘贴", 1.5f),
                Special(KeyKind.Clear, "清空", 1.5f),
                Special(KeyKind.Send, "发送", 1.5f),
                Special(KeyKind.Hide, "隐藏", 1.5f),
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
