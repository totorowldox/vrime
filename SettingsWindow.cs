using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vrime.Overlay;

namespace Vrime;

internal sealed class SettingsWindow : Window
{
    private readonly VrimeController _controller;
    private readonly VrOverlay _overlay;
    private readonly TextBox _host = Field(200), _port = Field(88), _interval = Field(88);
    private readonly CheckBox _notify = new() { Content = "Play notification sound on send" };
    private readonly CheckBox _startup = new() { Content = "Start vrime with SteamVR" };
    private readonly Slider _width = Range(30, 200), _distance = Range(20, 200), _drop = Range(0, 100),
        _tilt = Range(0, 90), _cursor = Range(3, 50);
    private readonly TextBlock _error = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
    private readonly bool? _initialStartup;

    public SettingsWindow(VrimeController controller, VrOverlay overlay)
    {
        _controller = controller;
        _overlay = overlay;
        Title = "vrime settings";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 520;
        MinWidth = 460;
        MinHeight = 300;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        FontSize = 15;
        Background = Brushes.White;
        var root = new DockPanel { Margin = new Thickness(22, 10, 22, 18) };
        Content = root;
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var reset = new Button { Content = "Restore defaults", Padding = new Thickness(12, 6, 12, 6) };
        reset.Click += (_, _) => Populate(new Settings(), _initialStartup.HasValue ? true : null);
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 86 };
        var apply = new Button { Content = "Apply", IsDefault = true, Width = 86, Margin = new Thickness(8, 0, 0, 0) };
        apply.Click += (_, _) => Apply();
        DockPanel.SetDock(apply, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        footer.Children.Add(apply);
        footer.Children.Add(cancel);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Children.Add(reset);
        DockPanel.SetDock(_error, Dock.Bottom);
        root.Children.Add(_error);
        var panel = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Section(string title) => panel.Children.Add(new TextBlock
        {
            Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.MidnightBlue,
            Margin = new Thickness(0, 12, 0, 6),
        });
        void Row(string label, Control field, string unit = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new Label { Content = label, Target = field, Width = 172, Padding = new Thickness(0, 3, 0, 3) });
            if (field is Slider slider)
            {
                var value = new TextBlock { Width = 68, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(value, Dock.Right);
                row.Children.Add(value);
                void Update() => value.Text = $"{slider.Value:0} {unit}";
                slider.ValueChanged += (_, _) => Update();
                Update();
            }
            row.Children.Add(field);
            panel.Children.Add(row);
        }
        Section("VRChat OSC");
        Row("Destination host", _host);
        Row("UDP port", _port);
        Row("Send interval (seconds)", _interval);
        panel.Children.Add(_notify);
        Section("Keyboard in VR");
        Row("Keyboard width", _width, "cm");
        Row("Distance ahead", _distance, "cm");
        Row("Below eye level", _drop, "cm");
        Row("Tilt", _tilt, "°");
        Row("Cursor diameter", _cursor, "mm");
        Section("SteamVR");
        _initialStartup = overlay.AutoLaunch;
        _startup.IsEnabled = _initialStartup.HasValue;
        panel.Children.Add(_startup);
        if (!_startup.IsEnabled) panel.Children.Add(new TextBlock
        {
            Text = "Connect to SteamVR to change startup preferences.", Foreground = Brushes.DimGray, FontSize = 13,
        });
        Populate(controller.Current, _initialStartup);
    }

    private static TextBox Field(double width) => new()
    {
        Width = width, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(5, 2, 5, 2),
    };

    private static Slider Range(int min, int max) => new()
    {
        Minimum = min, Maximum = max, IsSnapToTickEnabled = true, TickFrequency = 1,
        SmallChange = 1, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };

    private void Populate(Settings settings, bool? startup)
    {
        _host.Text = settings.Host;
        _port.Text = settings.Port.ToString();
        _interval.Text = settings.Interval.ToString();
        _notify.IsChecked = settings.Notify;
        _width.Value = settings.Overlay.WidthCm;
        _distance.Value = settings.Overlay.DistanceCm;
        _drop.Value = settings.Overlay.DropCm;
        _tilt.Value = settings.Overlay.TiltDegrees;
        _cursor.Value = settings.Overlay.CursorMm;
        _startup.IsChecked = startup;
        _error.Text = "";
    }

    private void Apply()
    {
        try
        {
            if (!int.TryParse(_port.Text, out int port)) throw new FormatException("Enter a whole number for the UDP port.");
            if (!float.TryParse(_interval.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out float interval))
                throw new FormatException("Enter a number for the send interval.");
            var next = new Settings
            {
                Host = _host.Text.Trim(), Port = port, Interval = interval, Notify = _notify.IsChecked == true,
                Overlay = new Placement
                {
                    WidthCm = (int)_width.Value, DistanceCm = (int)_distance.Value, DropCm = (int)_drop.Value,
                    TiltDegrees = (int)_tilt.Value, CursorMm = (int)_cursor.Value,
                },
            };
            next.Validate();
            _controller.Apply(next, _overlay);
            if (_startup.IsChecked is bool start && start != _initialStartup) _overlay.SetAutoLaunch(start);
            DialogResult = true;
        }
        catch (Exception e) when (e is FormatException or SocketException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _error.Text = e.Message;
        }
    }
}
