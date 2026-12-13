using System;
using System.Runtime.InteropServices;
using System.Threading;
using Forms = System.Windows.Forms;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Vrime.Keyboard;
using Vrime.Overlay;
using Vrime.Rime;

namespace Vrime;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        // SteamVR starts vrime with --background from the app manifest.
        bool launchedBySteamVR = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "--background");
        // Queue manual activation even if the first instance is still starting.
        using var activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\vrime.desktop", out bool first);
        if (!first)
        {
            if (!launchedBySteamVR) activation.Set();
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var controller = new VrimeController();
        using var overlay = new VrOverlay(controller, launchedBySteamVR);
        overlay.SteamVRQuit += app.Shutdown;
        MainWindow window = null;
        SettingsWindow settings = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / 30) };
        timer.Tick += (_, _) =>
        {
            if (activation.WaitOne(0)) ShowDesktop();
            controller.Tick();
            overlay.Tick();
            if (overlay.IsVisible || window?.IsVisible == true)
            {
                overlay.View.RepeatBackspace();
                if (overlay.View.Render() && overlay.IsVisible) overlay.Submit();
            }
            if (window?.IsVisible == true) window.UpdateStatus();
            var interval = TimeSpan.FromSeconds(1.0 / (overlay.IsVisible ? 90 : 30));
            if (timer.Interval != interval) timer.Interval = interval;
        };
        timer.Start();
        using var menu = new Forms.ContextMenuStrip();
        var desktopItem = menu.Items.Add("", null, (_, _) => ShowDesktop());
        var settingsItem = menu.Items.Add("", null, (_, _) => ShowSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        var exitItem = menu.Items.Add("", null, (_, _) => app.Shutdown());
        void UpdateMenu()
        {
            desktopItem.Text = Ui.T("Desktop keyboard", "桌面键盘", "桌面鍵盤");
            settingsItem.Text = Ui.Settings;
            exitItem.Text = Ui.T("Exit", "退出", "結束");
        }
        UpdateMenu();
        menu.Opening += (_, _) => UpdateMenu();
        using var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        using var tray = new Forms.NotifyIcon
        {
            Text = $"vrime {VrimeController.Version}", Icon = icon, ContextMenuStrip = menu, Visible = true,
        };
        tray.DoubleClick += (_, _) => ShowDesktop();
        app.Run();
        timer.Stop();

        void LoadTheme()
        {
            var dictionaries = app.Resources.MergedDictionaries;
            if (dictionaries.Count == 0)
                dictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml"),
                });
        }

        void ShowDesktop()
        {
            if (settings != null) { settings.Activate(); return; }
            LoadTheme();
            window ??= new MainWindow(controller, overlay, ShowSettings);
            if (overlay.View.Render() && overlay.IsVisible) overlay.Submit();
            window.UpdateStatus();
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void ShowSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            LoadTheme();
            settings = new SettingsWindow(controller, overlay);
            if (window?.IsVisible == true) settings.Owner = window;
            else settings.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { settings.ShowDialog(); }
            finally { settings = null; }
        }
    }
}

internal sealed class MainWindow : Window
{
    private readonly VrimeController _controller;
    private readonly VrOverlay _overlay;
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _toggle = new() { MinWidth = 120, Focusable = false };
    private readonly Button _settings = new() { MinWidth = 92, Focusable = false, Margin = new Thickness(8, 0, 0, 0) };
    private readonly System.Windows.Shapes.Ellipse _indicator = new() { Width = 8, Height = 8 };

    public MainWindow(VrimeController controller, VrOverlay overlay, Action showSettings)
    {
        _controller = controller;
        var view = overlay.View;
        _overlay = overlay;
        Title = "vrime";
        Width = 1100;
        Height = 625;
        MinWidth = 540;
        MinHeight = 320;
        Background = new SolidColorBrush(Color.FromRgb(0x1e, 0x1f, 0x24));
        FontSize = 14;
        UseLayoutRounding = true;
        InputMethod.SetIsInputMethodEnabled(this, false);
        var panel = new DockPanel();
        var toolbar = new DockPanel { Margin = new Thickness(14, 9, 14, 9) };
        _toggle.IsEnabled = overlay.Ready;
        _toggle.Click += (_, _) => { if (overlay.IsVisible) overlay.Hide(); else overlay.Show(); };
        _settings.Click += (_, _) => showSettings();
        DockPanel.SetDock(_settings, Dock.Right);
        toolbar.Children.Add(_settings);
        DockPanel.SetDock(_toggle, Dock.Right);
        toolbar.Children.Add(_toggle);
        toolbar.Children.Add(_indicator);
        _status.Foreground = Brushes.LightGray;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        toolbar.Children.Add(_status);
        var header = new Border
        {
            Child = toolbar, Background = new SolidColorBrush(Color.FromRgb(0x25, 0x26, 0x2c)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x38, 0x39, 0x40)), BorderThickness = new Thickness(0, 0, 0, 1),
        };
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        var surface = new DesktopSurface(view);
        Deactivated += (_, _) => surface.ClearMouse();
        panel.Children.Add(surface);
        Content = panel;
        PreviewKeyDown += HandleKey;
        PreviewKeyUp += HandleKey;
        PreviewTextInput += (_, e) =>
        {
            int mask = ModifierMask();
            if ((mask & (RimeKeys.ControlMask | RimeKeys.AltMask)) != 0) return;
            foreach (char c in e.Text)
                if (RimeKeys.IsPrintableAscii(c)) controller.HandleKey(c, mask);
            e.Handled = true;
        };
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
    }

    internal void UpdateStatus()
    {
        if (_status.Text != _overlay.Status)
        {
            _status.ToolTip = _status.Text = _overlay.Status;
            _toggle.IsEnabled = _overlay.Ready;
            _indicator.Fill = _overlay.Ready ? Brushes.MediumAquamarine : Brushes.LightSlateGray;
        }
        if (_settings.Content as string != Ui.Settings) _settings.Content = Ui.Settings;
        string label = _overlay.IsVisible ? Ui.T("Hide overlay", "隐藏浮窗", "隱藏浮動鍵盤")
            : Ui.T("Show overlay", "显示浮窗", "顯示浮動鍵盤");
        if (_toggle.Content as string != label) _toggle.Content = label;
    }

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
            if (key == Key.C) _controller.CopyMessage();
            else _controller.PasteMessage();
            return;
        }
        if (key == Key.F4 && (mask & RimeKeys.AltMask) != 0) return;
        int sym = RimeKeys.FromKey(key);
        if (sym == 0)
        {
            if ((mask & (RimeKeys.ControlMask | RimeKeys.AltMask)) == 0) return;
            sym = (int)MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 2);
            if (!RimeKeys.IsPrintableAscii(sym)) return;
            sym = char.ToLowerInvariant((char)sym);
        }
        e.Handled = true;
        if (own != 0 && e.IsRepeat) return;
        _controller.HandleKey(sym, e.IsUp ? mask | own | RimeKeys.ReleaseMask : mask & ~own);
    }
}
