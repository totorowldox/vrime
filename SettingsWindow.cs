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
    private readonly TextBox _host = Field(), _port = Field(), _interval = Field();
    private readonly CheckBox _notify = new() { Content = "Play notification sound on send" };
    private readonly CheckBox _startup = new() { Content = "Start vrime with SteamVR" };
    private readonly Slider _width = Range(30, 200), _distance = Range(20, 200), _drop = Range(0, 100),
        _tilt = Range(0, 90), _cursor = Range(3, 50);
    private readonly TextBlock _error = new() { Foreground = Brushes.LightSalmon, TextWrapping = TextWrapping.Wrap };
    private bool? _initialStartup;

    public SettingsWindow(VrimeController controller, VrOverlay overlay)
    {
        _controller = controller;
        _overlay = overlay;
        Title = $"Settings  ·  vrime {VrimeController.Version}";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 568;
        MinWidth = 490;
        MinHeight = 300;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        FontSize = 14;
        UseLayoutRounding = true;
        Background = new SolidColorBrush(Color.FromRgb(0x1e, 0x1f, 0x24));
        var root = new DockPanel { Margin = new Thickness(20, 6, 20, 18) };
        Content = root;
        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var reset = new Button { Content = "Restore defaults" };
        reset.Click += (_, _) => Populate(new Settings(), _initialStartup.HasValue ? true : null);
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 86 };
        var apply = new Button { Content = "Apply", IsDefault = true, Width = 86, Margin = new Thickness(8, 0, 0, 0) };
        apply.SetResourceReference(StyleProperty, "AccentButtonStyle");
        apply.Click += (_, _) => Apply();
        DockPanel.SetDock(apply, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        footer.Children.Add(apply);
        footer.Children.Add(cancel);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Children.Add(reset);
        DockPanel.SetDock(_error, Dock.Bottom);
        root.Children.Add(_error);
        var sections = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = sections, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var cardBrush = new SolidColorBrush(Color.FromRgb(0x2a, 0x2c, 0x33));
        var accent = new SolidColorBrush(Color.FromRgb(0xa8, 0xc6, 0xff));
        StackPanel Section(string title)
        {
            sections.Children.Add(new TextBlock
            {
                Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 14, 0, 7),
            });
            var content = new StackPanel();
            sections.Children.Add(new Border
            {
                Child = content, Background = cardBrush, CornerRadius = new CornerRadius(9),
                Padding = new Thickness(16, 9, 16, 9),
            });
            return content;
        }
        var panel = Section("VRChat OSC");
        void Row(string label, Control field, string unit = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new Label
            {
                Content = label, Target = field, Width = 158, Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            if (field is Slider slider)
            {
                var value = new TextBlock
                {
                    Width = 68, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = accent, FontWeight = FontWeights.SemiBold,
                };
                DockPanel.SetDock(value, Dock.Right);
                row.Children.Add(value);
                void Update() => value.Text = $"{slider.Value:0} {unit}";
                slider.ValueChanged += (_, _) => Update();
                Update();
            }
            row.Children.Add(field);
            panel.Children.Add(row);
        }
        Row("Destination host", _host);
        Row("UDP port", _port);
        Row("Send interval (sec)", _interval);
        panel.Children.Add(_notify);
        panel = Section("Keyboard in VR");
        Row("Keyboard width", _width, "cm");
        Row("Distance ahead", _distance, "cm");
        Row("Below eye level", _drop, "cm");
        Row("Tilt", _tilt, "°");
        Row("Cursor diameter", _cursor, "mm");
        panel = Section("SteamVR");
        panel.Children.Add(_startup);
        var hint = new TextBlock
        {
            Text = "Connect to SteamVR to change startup preferences.", Foreground = Brushes.LightGray, FontSize = 13,
            Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(hint);
        void RefreshStartup()
        {
            _initialStartup = overlay.AutoLaunch;
            _startup.IsChecked = _initialStartup;
            _startup.IsEnabled = _initialStartup.HasValue;
            hint.Visibility = _startup.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        }
        RefreshStartup();
        overlay.ConnectionChanged += RefreshStartup;
        Closed += (_, _) => overlay.ConnectionChanged -= RefreshStartup;
        Populate(controller.Current, _initialStartup);
    }

    private static TextBox Field() => new() { VerticalContentAlignment = VerticalAlignment.Center };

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
