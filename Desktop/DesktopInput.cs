using System;
using static Vrime.Rime.RimeKeys;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using Vrime.Rime;

namespace Vrime;

internal sealed class DesktopInput(ChatSession session, Action playKeySound)
{
    internal void Attach(Window window)
    {
        window.PreviewKeyDown += HandleKey;
        window.PreviewKeyUp += HandleKey;
        window.PreviewTextInput += HandleText;
    }

    private void HandleText(object sender, TextCompositionEventArgs e)
    {
        int mask = ModifierMask();
        if ((mask & (RimeKeys.ControlMask | RimeKeys.AltMask)) != 0) return;
        foreach (char c in e.Text)
        {
            if (!RimeKeys.IsPrintableAscii(c)) continue;
            session.HandleKey(c, mask);
            playKeySound();
        }
        e.Handled = true;
    }

    private static int FromKey(Key key) => key switch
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

    private static int ModifierMask()
    {
        var mods = System.Windows.Input.Keyboard.Modifiers;
        return ((mods & ModifierKeys.Shift) != 0 ? RimeKeys.ShiftMask : 0)
             | ((mods & ModifierKeys.Control) != 0 ? RimeKeys.ControlMask : 0)
             | ((mods & ModifierKeys.Alt) != 0 ? RimeKeys.AltMask : 0);
    }

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint key, uint mapType);

    private void HandleKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int own = key switch
        {
            Key.LeftShift or Key.RightShift => RimeKeys.ShiftMask,
            Key.LeftCtrl or Key.RightCtrl => RimeKeys.ControlMask,
            Key.LeftAlt or Key.RightAlt => RimeKeys.AltMask,
            _ => 0,
        };
        if (own == 0 && e.IsUp) return;
        int mask = ModifierMask();
        if (mask == RimeKeys.ControlMask && key is Key.C or Key.V)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (key == Key.C) session.CopyMessage();
            else session.PasteMessage();
            playKeySound();
            return;
        }
        if (key == Key.F4 && (mask & RimeKeys.AltMask) != 0) return;
        int sym = FromKey(key);
        if (sym == 0)
        {
            if ((mask & (RimeKeys.ControlMask | RimeKeys.AltMask)) == 0) return;
            sym = (int)MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 2);
            if (!RimeKeys.IsPrintableAscii(sym)) return;
            sym = char.ToLowerInvariant((char)sym);
        }
        e.Handled = true;
        if (own != 0 && e.IsRepeat) return;
        if (sym == BackSpace && mask == 0)
        {
            if (session.Backspace()) playKeySound();
            return;
        }
        session.HandleKey(sym, e.IsUp ? mask | own | RimeKeys.ReleaseMask : mask & ~own);
        if (e.IsDown) playKeySound();
    }
}
