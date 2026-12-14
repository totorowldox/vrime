using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Valve.VR;

namespace Vrime.Overlay;

/// <summary>A controller pointing ray in SteamVR tracking space (<see cref="SteamVrSession.Origin"/>).</summary>
internal readonly record struct VrRay(Vector3 Origin, Vector3 Direction);

/// <summary>Press/release edges of a digital input between two consecutive updates.</summary>
internal struct ButtonEdge
{
    internal bool Down { get; private set; }
    internal bool Pressed { get; private set; }
    internal bool Released { get; private set; }

    internal void Update(bool down)
    {
        Pressed = down && !Down;
        Released = !down && Down;
        Down = down;
    }
}

internal struct KeyHaptics
{
    private Queue<long> _pending;
    internal float Amplitude { get; private set; }

    internal void SetStrength(FeedbackLevel level)
    {
        Amplitude = level switch
        {
            FeedbackLevel.Off => 0f,
            FeedbackLevel.Low => 0.25f,
            FeedbackLevel.Medium => 0.55f,
            FeedbackLevel.High => 0.85f,
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
        if (level == FeedbackLevel.Off) CancelPending();
    }

    // Keep feedback clear of the trigger edge. SteamVR can ignore fStartSecondsFromNow.
    internal void Schedule(long now)
    {
        if (Amplitude > 0) (_pending ??= new Queue<long>(2)).Enqueue(now);
    }

    internal readonly bool TakeDue(long now)
    {
        if (_pending == null) return false;
        while (_pending.TryPeek(out long pressedAt))
        {
            long age = now - pressedAt;
            if (age < 32) return false;
            _pending.Dequeue();
            if (age <= 120) return true; // Don't replay old clicks after a dispatcher stall.
        }
        return false;
    }

    internal readonly void CancelPending() => _pending?.Clear();
}

/// <summary>
/// Reads the vrime SteamVR actions (pointer pose, click, toggle) for both hands and plays key haptics.
/// Created per SteamVR session: the constructor registers the action manifest and throws
/// <see cref="SteamVrException"/> if SteamVR rejects it. Call <see cref="Poll"/> once per tick, then query.
/// Per-tick read failures do not throw; they are reported by <see cref="Failure"/> and read as "no input".
/// </summary>
internal sealed class VrInput
{
    internal const int HandCount = 2;
    private static readonly string[] HandPaths = { "/user/hand/left", "/user/hand/right" };
    private static readonly uint ActionSetSize = (uint)Marshal.SizeOf<VRActiveActionSet_t>();
    private static readonly uint DigitalSize = (uint)Marshal.SizeOf<InputDigitalActionData_t>();
    private static readonly uint AnalogSize = (uint)Marshal.SizeOf<InputAnalogActionData_t>();
    private static readonly uint PoseSize = (uint)Marshal.SizeOf<InputPoseActionData_t>();

    private readonly ulong _pointerAction, _clickAction, _pullAction, _toggleAction, _hapticAction;
    private readonly ulong[] _hands = new ulong[HandCount];
    private readonly VRActiveActionSet_t[] _activeSets;
    private readonly TriggerCapture[] _triggers = new TriggerCapture[HandCount];
    private bool _valid, _capture, _dashboard;
    private EVRInputError _priorityError;
    private readonly SteamVrFailure?[] _hapticFailures = new SteamVrFailure?[HandCount];
    private readonly KeyHaptics[] _keyHaptics = new KeyHaptics[HandCount];
    private ButtonEdge _toggle;

    internal VrInput()
    {
        var input = OpenVR.Input;
        var manifest = Path.Combine(AppContext.BaseDirectory, "SteamVR", "actions.json");
        SteamVrSession.Check(input.SetActionManifestPath(manifest), "SetActionManifestPath");

        ulong actionSet = 0, typing = 0, pointer = 0, click = 0, pull = 0, toggle = 0, haptic = 0;
        SteamVrSession.Check(input.GetActionSetHandle("/actions/vrime", ref actionSet), "GetActionSetHandle");
        SteamVrSession.Check(input.GetActionSetHandle("/actions/typing", ref typing), "GetActionSetHandle typing");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/in/pointer", ref pointer), "GetActionHandle pointer");
        SteamVrSession.Check(input.GetActionHandle("/actions/typing/in/click", ref click), "GetActionHandle click");
        SteamVrSession.Check(input.GetActionHandle("/actions/typing/in/pull", ref pull), "GetActionHandle pull");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/in/toggle", ref toggle), "GetActionHandle toggle");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/out/haptic", ref haptic), "GetActionHandle haptic");
        for (var i = 0; i < HandCount; i++)
            SteamVrSession.Check(input.GetInputSourceHandle(HandPaths[i], ref _hands[i]), "GetInputSourceHandle " + HandPaths[i]);

        _pointerAction = pointer;
        _clickAction = click;
        _pullAction = pull;
        _toggleAction = toggle;
        _hapticAction = haptic;
        _activeSets = new[]
        {
            new VRActiveActionSet_t { ulActionSet = actionSet, ulRestrictedToDevice = OpenVR.k_ulInvalidInputValueHandle },
            new VRActiveActionSet_t { ulActionSet = typing, ulRestrictedToDevice = _hands[0] },
            new VRActiveActionSet_t { ulActionSet = typing, ulRestrictedToDevice = _hands[1] },
        };
    }

    private SteamVrFailure? _pollFailure;
    internal SteamVrFailure? Failure => _pollFailure ?? _hapticFailures[0] ?? _hapticFailures[1];
    internal EVRInputError PriorityError => _priorityError;

    /// <summary>The toggle button went down since the previous poll.</summary>
    internal bool TogglePressed => _toggle.Pressed;

    internal bool ClickPressed(int hand) => _triggers[hand].Pressed;
    internal bool ClickDown(int hand) => _triggers[hand].Down;

    internal void Poll(bool capture, bool dashboard)
    {
        _pollFailure = null;
        _dashboard = dashboard;
        if (!capture) _priorityError = EVRInputError.None;
        _capture = capture && !dashboard && _priorityError == EVRInputError.None;
        SetPriorities();
        _valid = SubmitActions();
        _toggle.Update(_valid && !dashboard && ReadButton(_toggleAction, OpenVR.k_ulInvalidInputValueHandle) == true);
        long now = Environment.TickCount64;
        for (int hand = 0; hand < HandCount; hand++)
        {
            ref var haptics = ref _keyHaptics[hand];
            if (!_valid || dashboard) haptics.CancelPending();
            else if (haptics.TakeDue(now)) RequestPulse(hand, haptics.Amplitude);
        }
    }

    private bool SetPriorities()
    {
        bool changed = false;
        for (int hand = 0; hand < HandCount; hand++)
        {
            ref var set = ref _activeSets[hand + 1];
            int priority = _triggers[hand].Priority(_capture);
            changed |= set.nPriority != priority;
            set.nPriority = priority;
        }
        return changed;
    }

    private bool SubmitActions()
    {
        var error = OpenVR.Input.UpdateActionState(_activeSets, ActionSetSize);
        if (_capture && error is EVRInputError.PermissionDenied or EVRInputError.InvalidPriority)
        {
            _priorityError = error;
            _capture = false;
            SetPriorities();
            error = OpenVR.Input.UpdateActionState(_activeSets, ActionSetSize);
        }
        if (error != EVRInputError.None) Fail("UpdateActionState", error);
        return error == EVRInputError.None;
    }

    internal void UpdateTrigger(int hand, bool hover, bool tracked)
    {
        bool? click = _valid && !_dashboard ? ReadButton(_clickAction, _hands[hand]) : null;
        float pull = 0;
        if (_capture && click == false)
        {
            var data = new InputAnalogActionData_t();
            var error = OpenVR.Input.GetAnalogActionData(_pullAction, ref data, AnalogSize, _hands[hand]);
            if (error != EVRInputError.None) Fail("GetAnalogActionData", error);
            else if (data.bActive) pull = data.x;
        }
        _triggers[hand].Update(_capture, _dashboard, hover, click, pull, Environment.TickCount64, tracked);
    }

    // Submit hover changes before returning to the dispatcher, rather than waiting a frame.
    internal void CommitHover(bool visible)
    {
        if (!visible)
            for (int hand = 0; hand < HandCount; hand++) _triggers[hand].Leave();
        if (SetPriorities()) SubmitActions();
    }

    /// <summary>The pointing ray of a hand, or false while that controller is untracked or the pose is unavailable.</summary>
    internal bool TryGetRay(int hand, out VrRay ray)
    {
        ray = default;
        if (!_valid || _dashboard) return false;
        var pose = new InputPoseActionData_t();
        var error = OpenVR.Input.GetPoseActionDataForNextFrame(_pointerAction, SteamVrSession.Origin, ref pose, PoseSize, _hands[hand]);
        if (error != EVRInputError.None)
        {
            Fail("GetPoseActionDataForNextFrame", error);
            return false;
        }
        if (!pose.bActive || !pose.pose.bPoseIsValid) return false;
        var m = pose.pose.mDeviceToAbsoluteTracking;
        ray = new VrRay(new Vector3(m.m3, m.m7, m.m11), new Vector3(-m.m2, -m.m6, -m.m10));
        return true;
    }

    internal void SetHapticStrength(FeedbackLevel level)
    {
        for (int hand = 0; hand < HandCount; hand++)
        {
            _keyHaptics[hand].SetStrength(level);
            if (level == FeedbackLevel.Off) _hapticFailures[hand] = null;
        }
    }

    internal void ScheduleKeyPulse(int hand) => _keyHaptics[hand].Schedule(Environment.TickCount64);

    private void RequestPulse(int hand, float amplitude)
    {
        var error = OpenVR.Input.TriggerHapticVibrationAction(_hapticAction, 0f, 0.045f, 150f, amplitude, _hands[hand]);
        _hapticFailures[hand] = error == EVRInputError.None ? null :
            new SteamVrFailure($"TriggerHapticVibrationAction ({HandPaths[hand]})", error.ToString());
    }

    private bool? ReadButton(ulong action, ulong restrictTo)
    {
        var data = new InputDigitalActionData_t();
        var error = OpenVR.Input.GetDigitalActionData(action, ref data, DigitalSize, restrictTo);
        if (error != EVRInputError.None)
        {
            Fail("GetDigitalActionData", error);
            return null;
        }
        return data.bActive ? data.bState : null;
    }

    private void Fail(string call, EVRInputError error) => _pollFailure ??= new SteamVrFailure(call, error.ToString());
}
