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
    private readonly SettingsCoordinator _preferences;
    private readonly VrOverlay _overlay;
    private readonly ComboBox _language = new();
    private readonly ComboBox _legends = new();
    private readonly ComboBox _keySound = new(), _haptics = new();
    private readonly TextBox _host = Field(), _port = Field(), _interval = Field();
    private readonly CheckBox _notify = new() { Content = Ui.T("Play notification sound on send", "发送时播放提示音", "傳送時播放提示音") };
    private readonly CheckBox _startup = new() { Content = Ui.T("Start vrime with SteamVR", "随 SteamVR 启动 vrime", "隨 SteamVR 啟動 vrime") };
    private readonly CheckBox _capture = new() { Content = Ui.T("Block trigger input to VR apps over the keyboard", "指向键盘时阻止扳机输入传给 VR 应用", "指向鍵盤時阻止扳機輸入傳給 VR 應用程式") };
    private readonly Slider _width = Range(30, 200), _distance = Range(20, 200), _drop = Range(0, 100),
        _tilt = Range(0, 90), _cursor = Range(3, 50);
    private readonly TextBlock _error = new() { Foreground = Brushes.LightSalmon, TextWrapping = TextWrapping.Wrap };
    private bool? _initialStartup;

    public SettingsWindow(SettingsCoordinator preferences, VrOverlay overlay)
    {
        _preferences = preferences;
        _overlay = overlay;
        Title = $"{Ui.Settings}  ·  vrime {Program.Version}";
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
        var reset = new Button { Content = Ui.T("Restore defaults", "恢复默认设置", "還原預設值") };
        reset.Click += (_, _) => Populate(new Settings(), _initialStartup.HasValue ? true : null);
        var cancel = new Button { Content = Ui.T("Cancel", "取消", "取消"), IsCancel = true, Width = 86 };
        var apply = new Button { Content = Ui.T("Apply", "应用", "套用"), IsDefault = true, Width = 86, Margin = new Thickness(8, 0, 0, 0) };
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
        var panel = Section(Ui.T("Interface", "界面", "介面"));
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
        _language.Items.Add(Ui.T("Follow Windows", "跟随 Windows", "跟隨 Windows"));
        _language.Items.Add("English");
        _language.Items.Add("简体中文");
        _language.Items.Add("繁體中文");
        Row(Ui.T("Language", "语言", "語言"), _language);
        _legends.Items.Add(Ui.T("Automatic (Rime schema)", "自动（跟随 Rime 方案）", "自動（依 Rime 方案）"));
        _legends.Items.Add(Ui.T("Latin only", "仅拉丁字母", "僅拉丁字母"));
        _legends.Items.Add(Ui.T("Zhuyin (Standard)", "注音（大千式）", "注音（大千式）"));
        _legends.Items.Add(Ui.T("Cangjie / Quick", "仓颉 / 速成", "倉頡 / 速成"));
        Row(Ui.T("Key labels", "按键标注", "按鍵標示"), _legends);
        panel = Section(Ui.T("Key feedback", "按键反馈", "按鍵回饋"));
        var levels = new[]
        {
            Ui.T("Off", "关闭", "關閉"), Ui.T("Low", "低", "低"),
            Ui.T("Medium", "中", "中"), Ui.T("High", "高", "高"),
        };
        _keySound.ItemsSource = _haptics.ItemsSource = levels;
        Row(Ui.T("Key sound", "按键音", "按鍵音"), _keySound);
        Row(Ui.T("Controller vibration", "手柄振动", "控制器震動"), _haptics);
        panel = Section("VRChat OSC");
        Row(Ui.T("Destination host", "目标主机", "目標位址"), _host);
        Row(Ui.T("UDP port", "UDP 端口", "UDP 連接埠"), _port);
        Row(Ui.T("Send interval (sec)", "发送间隔（秒）", "傳送間隔（秒）"), _interval);
        panel.Children.Add(_notify);
        panel = Section(Ui.T("Keyboard in VR", "VR 键盘", "VR 鍵盤"));
        Row(Ui.KeyboardWidth, _width, "cm");
        Row(Ui.T("Distance ahead", "前方距离", "前方距離"), _distance, "cm");
        Row(Ui.T("Below eye level", "低于视线", "低於視線"), _drop, "cm");
        Row(Ui.T("Tilt", "倾角", "傾角"), _tilt, "°");
        Row(Ui.CursorDiameter, _cursor, "mm");
        panel = Section("SteamVR");
        panel.Children.Add(_startup);
        var hint = new TextBlock
        {
            Text = Ui.T("Connect to SteamVR to change startup preferences.", "连接 SteamVR 后即可修改启动设置。", "連線至 SteamVR 後即可變更啟動設定。"), Foreground = Brushes.LightGray, FontSize = 13,
            Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(hint);
        panel.Children.Add(_capture);
        var permission = Hint();
        panel.Children.Add(permission);

        void RefreshPermission()
        {
            permission.Visibility = _capture.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            permission.Text = CaptureHint(overlay);
        }
        _capture.Checked += (_, _) => RefreshPermission();
        _capture.Unchecked += (_, _) => RefreshPermission();
        void RefreshStartup()
        {
            _initialStartup = overlay.AutoLaunch;
            _startup.IsChecked = _initialStartup;
            _startup.IsEnabled = _initialStartup.HasValue;
            hint.Visibility = _startup.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
            RefreshPermission();
        }
        RefreshStartup();
        overlay.ConnectionChanged += RefreshStartup;
        overlay.CaptureStatusChanged += RefreshPermission;
        Closed += (_, _) =>
        {
            overlay.ConnectionChanged -= RefreshStartup;
            overlay.CaptureStatusChanged -= RefreshPermission;
        };
        Populate(preferences.Current, _initialStartup);
    }

    private static TextBlock Hint() => new()
    {
        Foreground = Brushes.LightGray, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 2, 0, 4),
    };

    private static string CaptureHint(VrOverlay overlay)
    {
        if (!overlay.Ready) return Ui.T("Connect to SteamVR to check input permission.", "连接 SteamVR 后可检查输入权限。", "連線至 SteamVR 後可檢查輸入權限。");
        if (overlay.PriorityError != Valve.VR.EVRInputError.None)
            return Ui.T("Input not blocked: ", "未阻止输入：", "未阻止輸入：") + overlay.PriorityError;
        if (overlay.TriggerPermission == true)
            return Ui.T("SteamVR allows input blocking. Only the pointing hand is affected.", "SteamVR 已授权，仅影响指向键盘的手柄。", "SteamVR 已授權，僅影響指向鍵盤的控制器。");
        if (overlay.TriggerPermission == null)
            return Ui.T("Cannot read SteamVR input permission. Trigger input will pass through.", "无法读取 SteamVR 输入权限，扳机输入将透传。", "無法讀取 SteamVR 輸入權限，扳機輸入將傳給其他應用程式。");
        return Ui.T("Input not blocked. In SteamVR Settings → Developer, enable global input from overlays (Experimental). This affects all overlays.",
            "未阻止输入。在 SteamVR 设置 → 开发者中启用来自浮窗的全局输入（实验性）。此权限适用于所有浮窗。",
            "未阻止輸入。在 SteamVR 設定 → 開發人員中啟用來自浮動視窗的全域輸入（實驗性）。此權限適用於所有浮動視窗。");
    }

    private static TextBox Field() => new() { VerticalContentAlignment = VerticalAlignment.Center };

    private static Slider Range(int min, int max) => new()
    {
        Minimum = min, Maximum = max, IsSnapToTickEnabled = true, TickFrequency = 1,
        SmallChange = 1, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };

    private void Populate(Settings settings, bool? startup)
    {
        _language.SelectedIndex = (int)settings.Language;
        _legends.SelectedIndex = (int)settings.Legends;
        _keySound.SelectedIndex = (int)settings.KeySoundVolume;
        _haptics.SelectedIndex = (int)settings.HapticStrength;
        _host.Text = settings.Host;
        _port.Text = settings.Port.ToString();
        _interval.Text = settings.Interval.ToString();
        _notify.IsChecked = settings.Notify;
        _capture.IsChecked = settings.CaptureTriggers;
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
            if (!int.TryParse(_port.Text, out int port)) throw new FormatException(Ui.T("Enter a whole number for the UDP port.", "UDP 端口请输入整数。", "UDP 連接埠請輸入整數。"));
            if (!float.TryParse(_interval.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out float interval))
                throw new FormatException(Ui.T("Enter a number for the send interval.", "发送间隔请输入数字。", "傳送間隔請輸入數字。"));
            var next = new Settings
            {
                Language = (UiLanguage)_language.SelectedIndex,
                Legends = (Keyboard.KeyLegends)_legends.SelectedIndex,
                KeySoundVolume = (FeedbackLevel)_keySound.SelectedIndex,
                HapticStrength = (FeedbackLevel)_haptics.SelectedIndex,
                Host = _host.Text.Trim(), Port = port, Interval = interval, Notify = _notify.IsChecked == true,
                CaptureTriggers = _capture.IsChecked == true,
                Overlay = new Placement
                {
                    WidthCm = (int)_width.Value, DistanceCm = (int)_distance.Value, DropCm = (int)_drop.Value,
                    TiltDegrees = (int)_tilt.Value, CursorMm = (int)_cursor.Value,
                },
            };
            _preferences.Apply(next, _overlay, _startup.IsChecked != _initialStartup ? _startup.IsChecked : null);
            DialogResult = true;
        }
        catch (Exception e) when (e is FormatException or SocketException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _error.Text = e.Message;
        }
    }
}
