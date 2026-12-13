using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Vrime.Keyboard;

// A child HWND keeps DXGI presentation independent of WPF composition and DPI scaling.
internal sealed class DesktopSurface : HwndHost
{
    private readonly KeyboardView _view;
    private bool _tracking;

    internal DesktopSurface(KeyboardView view)
    {
        _view = view;
        Focusable = false;
        IsVisibleChanged += (_, _) =>
        {
            if (Handle == 0) return;
            if (!IsVisible) ClearMouse();
            _view.AttachDesktop(IsVisible ? Handle : 0);
        };
    }

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        const int child = 0x40000000, visible = 0x10000000;
        var hwnd = CreateWindowExW(0, "STATIC", null, child | visible, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (hwnd == 0) throw new Win32Exception();
        if (IsVisible) _view.AttachDesktop(hwnd);
        return new HandleRef(this, hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        _view.AttachDesktop(0);
        DestroyWindow(hwnd.Handle);
    }

    // A fixed desired size would force the HWND beyond smaller windows; native children aren't clipped by WPF.
    protected override Size MeasureOverride(Size available) => default;

    protected override Size ArrangeOverride(Size finalSize)
    {
        double scale = Math.Min(finalSize.Width / KeyboardGeometry.Width, finalSize.Height / KeyboardGeometry.Height);
        return base.ArrangeOverride(new Size(KeyboardGeometry.Width * scale, KeyboardGeometry.Height * scale));
    }

    internal void ClearMouse()
    {
        _tracking = false;
        _view.SetPointer(2, null);
    }

    protected override nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int move = 0x200, down = 0x201, up = 0x202, leave = 0x2a3, hitTest = 0x84;
        switch (msg)
        {
            case hitTest:
                // STATIC otherwise returns HTTRANSPARENT and the parent receives the click.
                handled = true;
                return 1;
            case move:
            case down:
                if (!_tracking)
                {
                    var track = new Track { Size = Marshal.SizeOf<Track>(), Flags = 2, Window = hwnd };
                    _tracking = TrackMouseEvent(ref track);
                }
                if (GetClientRect(hwnd, out var bounds) && bounds.Right > 0 && bounds.Bottom > 0)
                {
                    _view.SetPointer(2, new Vector2((short)lParam / (float)bounds.Right,
                        1 - (short)(lParam >> 16) / (float)bounds.Bottom));
                    if (msg == down) _view.Press(2);
                }
                handled = true;
                break;
            case up: _view.Release(2); break;
            case leave: ClearMouse(); break;
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Track { public int Size, Flags; public nint Window; public int HoverTime; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(int exStyle, string name, string title, int style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Bounds bounds);
    [DllImport("user32")] private static extern bool TrackMouseEvent(ref Track track);
}
