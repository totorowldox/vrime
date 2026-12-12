using System.Collections.Generic;
using Vrime.Rime;

namespace Vrime.Keyboard
{
    public enum KeyKind
    {
        Char,
        Keysym,
        Shift,
        AsciiToggle,
        Send,
        Clear,
        Hide,
    }

    public sealed class KeyDef
    {
        public KeyKind Kind;
        public string Label;
        public char Char;
        public char ShiftChar;
        public int Keysym;
        /// <summary>Width in key units; offset is the gap before the key, also in units.</summary>
        public float Width = 1f;
        public float Offset;
    }

    /// <summary>US QWERTY layout, 14.5 units wide.</summary>
    public static class KeyboardLayout
    {
        public const float RowUnits = 14.5f;

        public static readonly IReadOnlyList<IReadOnlyList<KeyDef>> Rows = new[]
        {
            Row(Chars("`1234567890-=", "~!@#$%^&*()_+"), new[] { Sym("⌫", RimeKeys.BackSpace, 1.5f) }),
            Row(Indent(Chars("qwertyuiop[]\\", "QWERTYUIOP{}|"), 1.5f)),
            Row(Indent(Chars("asdfghjkl;'", "ASDFGHJKL:\""), 1.5f), new[] { Sym("⏎", RimeKeys.Return, 2f) }),
            Row(new[] { Special(KeyKind.Shift, "⇧", 2.5f) }, Chars("zxcvbnm,./", "ZXCVBNM<>?"), new[] { Special(KeyKind.Shift, "⇧", 2f) }),
            Row(new[]
            {
                Special(KeyKind.AsciiToggle, "中", 1.5f),
                Sym("←", RimeKeys.Left, 1f),
                Sym("→", RimeKeys.Right, 1f),
                Sym("", RimeKeys.Space, 5.5f),
                Special(KeyKind.Clear, "清空", 1.5f),
                Special(KeyKind.Send, "发送", 2f),
                Special(KeyKind.Hide, "隐藏", 2f),
            }),
        };

        private static KeyDef[] Chars(string normal, string shifted)
        {
            var keys = new KeyDef[normal.Length];
            for (var i = 0; i < normal.Length; i++)
                keys[i] = new KeyDef { Kind = KeyKind.Char, Char = normal[i], ShiftChar = shifted[i] };
            return keys;
        }

        private static KeyDef[] Indent(KeyDef[] keys, float units)
        {
            keys[0].Offset = units;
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
