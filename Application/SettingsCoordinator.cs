using System;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using Vrime.Output;
using Vrime.Overlay;

namespace Vrime;

internal sealed class SettingsCoordinator : IDisposable
{
    private readonly ChatSession _session;
    private ChatboxService _chatbox;
    internal Settings Current { get; private set; } = new();
    internal KeySound KeySound { get; } = new();

    internal SettingsCoordinator(ChatSession session)
    {
        _session = session;
        string error = null;
        try
        {
            Current = Settings.Load();
            _chatbox = Connect(Current);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or SocketException)
        {
            error = e.Message;
        }
        Publish(error);
    }

    private static ChatboxService Connect(Settings settings) => new(settings.Host, settings.Port, settings.Interval);

    private void Publish(string error = null)
    {
        Ui.SetLanguage(Current.Language);
        KeySound.SetVolume(Current.KeySoundVolume);
        _session.Configure(_chatbox, Current.Notify, Current.Legends, error);
    }

    internal void Apply(Settings next, VrOverlay overlay, bool? autoLaunch)
    {
        next.Validate();
        bool reconnect = _chatbox == null || next.Host != Current.Host || next.Port != Current.Port;
        var replacement = reconnect ? Connect(next) : null;
        try
        {
            overlay.ApplyPlacement(next.Overlay);
            next.Save();
        }
        catch (Exception failure)
        {
            replacement?.Dispose();
            try { overlay.ApplyPlacement(Current.Overlay); }
            catch (InvalidOperationException rollback)
            {
                throw new InvalidOperationException($"{failure.Message} — {rollback.Message}", failure);
            }
            throw;
        }

        if (replacement != null)
        {
            _chatbox?.Dispose();
            _chatbox = replacement;
        }
        _chatbox.MinSendInterval = next.Interval;
        Current = next;
        overlay.ConfigureInput(next.CaptureTriggers, next.HapticStrength);
        Publish();

        // SteamVR owns this preference; a failure doesn't undo the saved local settings.
        if (autoLaunch is bool enabled) overlay.SetAutoLaunch(enabled);
    }

    public void Dispose()
    {
        KeySound.Dispose();
        _chatbox?.Dispose();
    }
}
