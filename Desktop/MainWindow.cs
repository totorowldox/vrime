using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vrime.Keyboard;
using Vrime.Overlay;

namespace Vrime;

internal sealed class MainWindow : Window
{
    private readonly VrOverlay _overlay;
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _toggle = new() { MinWidth = 120, Focusable = false };
    private readonly Button _settings = new() { MinWidth = 92, Focusable = false, Margin = new Thickness(8, 0, 0, 0) };
    private readonly System.Windows.Shapes.Ellipse _indicator = new() { Width = 8, Height = 8 };

    internal MainWindow(ChatSession session, KeyboardView view, VrOverlay overlay, Action showSettings)
    {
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
        new DesktopInput(session).Attach(this);
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
    }

    internal void UpdateStatus()
    {
        var status = _overlay.Status;
        if (_status.Text != status || _toggle.IsEnabled != _overlay.Ready)
        {
            _status.ToolTip = _status.Text = status;
            _toggle.IsEnabled = _overlay.Ready;
            _indicator.Fill = _overlay.Ready ? Brushes.MediumAquamarine : Brushes.LightSlateGray;
        }
        if (_settings.Content as string != Ui.Settings) _settings.Content = Ui.Settings;
        string label = _overlay.IsVisible ? Ui.T("Hide overlay", "隐藏浮窗", "隱藏浮動鍵盤")
            : Ui.T("Show overlay", "显示浮窗", "顯示浮動鍵盤");
        if (_toggle.Content as string != label) _toggle.Content = label;
    }
}
