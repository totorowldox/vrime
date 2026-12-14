using System;
using System.IO;
using System.Threading;
using Forms = System.Windows.Forms;
using System.Windows;
using System.Windows.Threading;
using Vrime.Keyboard;
using Vrime.Overlay;
using Vrime.Rime;

namespace Vrime;

internal static class Program
{
    internal static readonly string Version = typeof(Program).Assembly.GetName().Version.ToString(3);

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
        using var engine = new RimeEngine();
        var session = new ChatSession(engine, new WindowsClipboard());
        using var preferences = new SettingsCoordinator(session);
        var dataRoot = Path.Combine(Settings.DirectoryPath, "Rime");
        engine.Start(Path.Combine(dataRoot, "user"), Path.Combine(dataRoot, "logs"), Version);

        var view = new Lazy<KeyboardView>(() => new KeyboardView(session, preferences.KeySound.Play));
        var overlay = new VrOverlay(view, preferences.Current.Overlay, launchedBySteamVR);
        overlay.ConfigureInput(preferences.Current.CaptureTriggers, preferences.Current.HapticStrength);
        overlay.SteamVRQuit += app.Shutdown;
        MainWindow window = null;
        SettingsWindow settings = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / 30) };
        timer.Tick += (_, _) =>
        {
            if (activation.WaitOne(0)) ShowDesktop();
            session.Tick();
            overlay.Tick();
            if (overlay.IsVisible || window?.IsVisible == true)
            {
                if (view.Value.RepeatBackspace() is int pointer) overlay.ScheduleKeyPulse(pointer);
                Render();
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
            Text = $"vrime {Version}", Icon = icon, ContextMenuStrip = menu, Visible = true,
        };
        tray.DoubleClick += (_, _) => ShowDesktop();
        try { app.Run(); }
        finally
        {
            timer.Stop();
            overlay.Dispose();
            if (view.IsValueCreated) view.Value.Dispose();
        }

        void Render()
        {
            if (view.Value.Render() && overlay.IsVisible) overlay.Submit();
        }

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
            window ??= new MainWindow(new DesktopInput(session, preferences.KeySound.Play), view.Value, overlay, ShowSettings);
            Render();
            window.UpdateStatus();
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void ShowSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            LoadTheme();
            settings = new SettingsWindow(preferences, overlay);
            if (window?.IsVisible == true) settings.Owner = window;
            else settings.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { settings.ShowDialog(); }
            finally { settings = null; }
        }
    }
}
