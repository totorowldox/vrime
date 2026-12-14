using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Valve.VR;

namespace Vrime.Overlay;

/// <summary>Where the SteamVR connection is in its lifecycle. Only <see cref="Ready"/> means OpenVR is initialised.</summary>
internal enum SteamVrState
{
    /// <summary>No probe has run yet.</summary>
    NotStarted,
    /// <summary>No vrserver process of this session is running; probing periodically.</summary>
    WaitingForServer,
    /// <summary>vrserver was found but opening the session failed (see <see cref="SteamVrSession.Failure"/>); retrying periodically.</summary>
    Retrying,
    /// <summary>OpenVR is initialised, the application is registered and all <see cref="SteamVrSession.Opened"/> handlers succeeded.</summary>
    Ready,
    /// <summary>vrserver exited while the session was ready; probing resumes after a pause.</summary>
    Disconnected,
    /// <summary>SteamVR asked to quit but this process was started by hand; waiting for vrserver to exit before probing again.</summary>
    ShuttingDown,
    /// <summary>SteamVR asked to quit and this process, started by SteamVR, acknowledged that it will exit. Terminal.</summary>
    Quit,
}

/// <summary>A failed OpenVR call: the call name and the raw (untranslated) error name.</summary>
internal readonly record struct SteamVrFailure(string Call, string Error)
{
    public override string ToString() => $"{Call} failed: {Error}";
}

internal sealed class SteamVrException : InvalidOperationException
{
    internal SteamVrException(string call, string error) : this(new SteamVrFailure(call, error)) { }

    internal SteamVrException(SteamVrFailure failure) : base(failure.ToString()) => Failure = failure;

    internal SteamVrFailure Failure { get; }
}

/// <summary>
/// Attaches to an already running SteamVR as an overlay application, registers vrime with it and
/// tracks the connection through <see cref="SteamVrState"/>. It never starts SteamVR and never throws
/// for a missing or restarting SteamVR, so callers stay usable without it. UI thread only.
/// Resources that depend on the connection (overlays, controller actions) are created by
/// <see cref="Opened"/> handlers and released by <see cref="Closing"/> handlers.
/// </summary>
internal sealed class SteamVrSession : IDisposable
{
    internal const string AppKey = "vrime";
    internal const string InitCall = "OpenVR.Init";
    internal const ETrackingUniverseOrigin Origin = ETrackingUniverseOrigin.TrackingUniverseStanding;
    private const long ProbeIntervalMs = 3000;

    // Steam counts SteamVR as running until every process it launched exits.
    private readonly bool _exitWithSteamVR;
    private Process _server;
    private long _nextProbe;

    internal SteamVrSession(bool exitWithSteamVR) => _exitWithSteamVR = exitWithSteamVR;

    internal SteamVrState State { get; private set; } = SteamVrState.NotStarted;
    internal bool IsReady => State == SteamVrState.Ready;

    /// <summary>Why the last open attempt failed; set only in <see cref="SteamVrState.Retrying"/>.</summary>
    internal SteamVrFailure? Failure { get; private set; }

    /// <summary>Non-fatal problem registering vrime with SteamVR (startup/bindings may be affected); cleared on each open.</summary>
    internal SteamVrFailure? RegistrationFailure { get; private set; }

    /// <summary>DXGI adapter SteamVR renders on, or -1 when not ready.</summary>
    internal int Adapter { get; private set; } = -1;

    /// <summary>
    /// Raised once OpenVR is initialised and vrime is registered, before the state becomes Ready.
    /// A handler that throws <see cref="SteamVrException"/> fails the open: <see cref="Closing"/> is raised
    /// and the session retries later. Other exceptions propagate.
    /// </summary>
    internal event Action Opened;

    /// <summary>
    /// Raised before OpenVR is shut down; the argument says whether vrserver is still alive, so handlers
    /// may destroy their OpenVR resources only then. Also raised when <see cref="Opened"/> handlers failed.
    /// </summary>
    internal event Action<bool> Closing;

    /// <summary>Raised whenever <see cref="IsReady"/> changes, after the state is updated.</summary>
    internal event Action ConnectionChanged;

    /// <summary>Raised when SteamVR quits and this process, launched by SteamVR, must exit.</summary>
    internal event Action QuitRequested;

    internal bool? TriggerPermission { get; private set; }
    internal event Action TriggerPermissionChanged;
    private long _nextPermissionCheck;

    private void ReadTriggerPermission()
    {
        _nextPermissionCheck = Environment.TickCount64 + 2000;
        var error = EVRSettingsError.None;
        bool value = OpenVR.Settings.GetBool(OpenVR.k_pch_SteamVR_Section,
            OpenVR.k_pch_SteamVR_AllowGlobalActionSetPriority, ref error);
        bool? permission = error == EVRSettingsError.None ? value : null;
        if (permission == TriggerPermission) return;
        TriggerPermission = permission;
        TriggerPermissionChanged?.Invoke();
    }

    internal bool? AutoLaunch => IsReady && OpenVR.Applications.IsApplicationInstalled(AppKey)
        ? OpenVR.Applications.GetApplicationAutoLaunch(AppKey) : null;

    internal void SetAutoLaunch(bool enabled)
    {
        if (!IsReady) throw new SteamVrException("SetApplicationAutoLaunch", "NotConnected");
        Check(OpenVR.Applications.SetApplicationAutoLaunch(AppKey, enabled), "SetApplicationAutoLaunch");
    }

    internal void Tick()
    {
        switch (State)
        {
            case SteamVrState.Quit:
                return;
            case SteamVrState.Ready:
                if (_server.HasExited) Close(false, SteamVrState.Disconnected, null);
                else PollEvents();
                if (IsReady && Environment.TickCount64 >= _nextPermissionCheck) ReadTriggerPermission();
                return;
            default:
                Probe();
                return;
        }
    }

    public void Dispose()
    {
        if (IsReady)
        {
            bool alive = _server != null && !_server.HasExited;
            State = SteamVrState.Quit;
            Adapter = -1;
            Closing?.Invoke(alive);
            OpenVR.Shutdown();
        }
        _server?.Dispose();
        _server = null;
    }

    private void Probe()
    {
        if (Environment.TickCount64 < _nextProbe) return;
        _nextProbe = Environment.TickCount64 + ProbeIntervalMs;
        if (State == SteamVrState.ShuttingDown && !_server.HasExited) return;

        _server?.Dispose();
        // OpenVR.Init would launch SteamVR; only attach when it is already running.
        _server = FindServer();
        if (_server == null)
        {
            State = SteamVrState.WaitingForServer;
            Failure = null;
            return;
        }

        var initError = EVRInitError.None;
        OpenVR.Init(ref initError, EVRApplicationType.VRApplication_Overlay);
        if (initError != EVRInitError.None)
        {
            State = SteamVrState.Retrying;
            Failure = new SteamVrFailure(InitCall, initError.ToString());
            return;
        }

        try
        {
            int adapter = -1;
            OpenVR.System.GetDXGIOutputInfo(ref adapter);
            Adapter = adapter;
            Register();
            Opened?.Invoke();
        }
        catch (SteamVrException e)
        {
            Close(true, SteamVrState.Retrying, e.Failure);
            return;
        }

        State = SteamVrState.Ready;
        Failure = null;
        ReadTriggerPermission();
        ConnectionChanged?.Invoke();
    }

    private static Process FindServer()
    {
        using var self = Process.GetCurrentProcess();
        Process found = null;
        foreach (var process in Process.GetProcessesByName("vrserver"))
        {
            try
            {
                if (found == null && !process.HasExited && process.SessionId == self.SessionId)
                {
                    found = process;
                    continue;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                // The process exited or is not inspectable; treat it as absent.
            }
            process.Dispose();
        }
        return found;
    }

    private void Close(bool serverAlive, SteamVrState next, SteamVrFailure? failure)
    {
        bool wasReady = State == SteamVrState.Ready;
        Adapter = -1;
        State = next;
        Failure = failure;
        _nextProbe = Environment.TickCount64 + ProbeIntervalMs;
        Closing?.Invoke(serverAlive);
        OpenVR.Shutdown();
        if (wasReady) ConnectionChanged?.Invoke();
    }

    private void PollEvents()
    {
        var ev = new VREvent_t();
        var size = (uint)Marshal.SizeOf<VREvent_t>();
        while (OpenVR.System.PollNextEvent(ref ev, size))
        {
            if ((EVREventType)ev.eventType == EVREventType.VREvent_SteamVRSectionSettingChanged)
                _nextPermissionCheck = 0;
            if ((EVREventType)ev.eventType != EVREventType.VREvent_Quit) continue;
            if (_exitWithSteamVR)
            {
                OpenVR.System.AcknowledgeQuit_Exiting();
                Close(false, SteamVrState.Quit, null);
                QuitRequested?.Invoke();
            }
            else
            {
                // Started by hand: stay in the tray. Acknowledging would promise SteamVR that this process exits.
                Close(false, SteamVrState.ShuttingDown, null);
            }
            return;
        }
    }

    // Registration problems leave SteamVR usable, so they are reported rather than failing the open.
    private void Register()
    {
        RegistrationFailure = null;
        var apps = OpenVR.Applications;
        var wasInstalled = apps.IsApplicationInstalled(AppKey);
        // Re-adding every start keeps the registered path right if the player was moved.
        var manifest = Path.Combine(AppContext.BaseDirectory, "SteamVR", "vrime.vrmanifest");
        var error = apps.AddApplicationManifest(manifest, false);
        if (error != EVRApplicationError.None)
        {
            Warn("AddApplicationManifest", error);
            return;
        }
        // Enable autostart only on first registration; afterwards the user's SteamVR setting wins.
        if (!wasInstalled)
        {
            error = apps.SetApplicationAutoLaunch(AppKey, true);
            if (error != EVRApplicationError.None) Warn("SetApplicationAutoLaunch", error);
        }
        // When started by hand rather than by SteamVR, tie this process to the app key.
        // Fails harmlessly if SteamVR already identified the process when launching it.
        using var self = Process.GetCurrentProcess();
        error = apps.IdentifyApplication((uint)self.Id, AppKey);
        if (error != EVRApplicationError.None) Trace.TraceInformation($"IdentifyApplication: {error}");
    }

    private void Warn(string call, EVRApplicationError error)
    {
        Trace.TraceWarning($"{call} failed: {error}");
        RegistrationFailure ??= new SteamVrFailure(call, error.ToString());
    }

    internal static void Check(EVROverlayError error, string call)
    {
        if (error != EVROverlayError.None) throw new SteamVrException(call, error.ToString());
    }

    internal static void Check(EVRInputError error, string call)
    {
        if (error != EVRInputError.None) throw new SteamVrException(call, error.ToString());
    }

    internal static void Check(EVRApplicationError error, string call)
    {
        if (error != EVRApplicationError.None) throw new SteamVrException(call, error.ToString());
    }
}
