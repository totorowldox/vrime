using System.Windows.Input;

namespace Vrime.Rime
{
    /// <summary>X11 keysyms and modifier masks as expected by RimeProcessKey.</summary>
    public static class RimeKeys
    {
        public const int ShiftMask = 1 << 0;
        public const int LockMask = 1 << 1;
        public const int ControlMask = 1 << 2;
        public const int AltMask = 1 << 3;
        public const int ReleaseMask = 1 << 30;

        public const int Space = 0x0020;
        public const int BackSpace = 0xff08;
        public const int Tab = 0xff09;
        public const int Return = 0xff0d;
        public const int Escape = 0xff1b;
        public const int Home = 0xff50;
        public const int Left = 0xff51;
        public const int Up = 0xff52;
        public const int Right = 0xff53;
        public const int Down = 0xff54;
        public const int PageUp = 0xff55;
        public const int PageDown = 0xff56;
        public const int End = 0xff57;
        public const int F1 = 0xffbe;
        public const int ShiftL = 0xffe1;
        public const int ShiftR = 0xffe2;
        public const int ControlL = 0xffe3;
        public const int ControlR = 0xffe4;
        public const int CapsLock = 0xffe5;
        public const int AltL = 0xffe9;
        public const int AltR = 0xffea;
        public const int Delete = 0xffff;

        /// <summary>Printable ASCII maps 1:1 onto Latin-1 keysyms.</summary>
        public static bool IsPrintableAscii(int c) => c >= 0x20 && c <= 0x7e;

        public static int FromKey(Key key) => key switch
        {
            Key.Back => BackSpace, Key.Tab => Tab, Key.Return => Return,
            Key.Escape => Escape, Key.Delete => Delete, Key.Home => Home, Key.End => End,
            Key.Left => Left, Key.Right => Right, Key.Up => Up, Key.Down => Down,
            Key.PageUp => PageUp, Key.PageDown => PageDown,
            Key.LeftShift => ShiftL, Key.RightShift => ShiftR,
            Key.LeftCtrl => ControlL, Key.RightCtrl => ControlR,
            Key.LeftAlt => AltL, Key.RightAlt => AltR, Key.CapsLock => CapsLock,
            >= Key.F1 and <= Key.F12 => F1 + (key - Key.F1),
            _ => 0,
        };
    }
}
