using System;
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
    private static readonly uint PoseSize = (uint)Marshal.SizeOf<InputPoseActionData_t>();

    private readonly ulong _pointerAction, _clickAction, _toggleAction, _hapticAction;
    private readonly ulong[] _hands = new ulong[HandCount];
    private readonly VRActiveActionSet_t[] _activeSets;
    private readonly ButtonEdge[] _clicks = new ButtonEdge[HandCount];
    private ButtonEdge _toggle;

    internal VrInput()
    {
        var input = OpenVR.Input;
        var manifest = Path.Combine(AppContext.BaseDirectory, "SteamVR", "actions.json");
        SteamVrSession.Check(input.SetActionManifestPath(manifest), "SetActionManifestPath");

        ulong actionSet = 0, pointer = 0, click = 0, toggle = 0, haptic = 0;
        SteamVrSession.Check(input.GetActionSetHandle("/actions/vrime", ref actionSet), "GetActionSetHandle");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/in/pointer", ref pointer), "GetActionHandle pointer");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/in/click", ref click), "GetActionHandle click");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/in/toggle", ref toggle), "GetActionHandle toggle");
        SteamVrSession.Check(input.GetActionHandle("/actions/vrime/out/haptic", ref haptic), "GetActionHandle haptic");
        for (var i = 0; i < HandCount; i++)
            SteamVrSession.Check(input.GetInputSourceHandle(HandPaths[i], ref _hands[i]), "GetInputSourceHandle " + HandPaths[i]);

        _pointerAction = pointer;
        _clickAction = click;
        _toggleAction = toggle;
        _hapticAction = haptic;
        _activeSets = new[]
        {
            new VRActiveActionSet_t { ulActionSet = actionSet, ulRestrictedToDevice = OpenVR.k_ulInvalidInputValueHandle },
        };
    }

    /// <summary>The first input error since the last <see cref="Poll"/>, or null.</summary>
    internal SteamVrFailure? Failure { get; private set; }

    /// <summary>The toggle button went down since the previous poll.</summary>
    internal bool TogglePressed => _toggle.Pressed;

    internal bool ClickPressed(int hand) => _clicks[hand].Pressed;
    internal bool ClickReleased(int hand) => _clicks[hand].Released;

    /// <summary>Refreshes action state and button edges. If SteamVR cannot update, every button reads as released.</summary>
    internal void Poll()
    {
        Failure = null;
        var updated = OpenVR.Input.UpdateActionState(_activeSets, ActionSetSize);
        if (updated != EVRInputError.None) Fail("UpdateActionState", updated);
        bool ok = updated == EVRInputError.None;
        _toggle.Update(ok && IsDown(_toggleAction, OpenVR.k_ulInvalidInputValueHandle, "GetDigitalActionData toggle"));
        for (var hand = 0; hand < HandCount; hand++)
            _clicks[hand].Update(ok && IsDown(_clickAction, _hands[hand], "GetDigitalActionData click"));
    }

    /// <summary>The pointing ray of a hand, or false while that controller is untracked or the pose is unavailable.</summary>
    internal bool TryGetRay(int hand, out VrRay ray)
    {
        ray = default;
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

    /// <summary>Short key-press vibration on one controller.</summary>
    internal void Pulse(int hand)
    {
        var error = OpenVR.Input.TriggerHapticVibrationAction(_hapticAction, 0f, 0.02f, 150f, 0.4f, _hands[hand]);
        if (error != EVRInputError.None) Fail("TriggerHapticVibrationAction", error);
    }

    private bool IsDown(ulong action, ulong restrictTo, string call)
    {
        var data = new InputDigitalActionData_t();
        var error = OpenVR.Input.GetDigitalActionData(action, ref data, DigitalSize, restrictTo);
        if (error != EVRInputError.None)
        {
            Fail(call, error);
            return false;
        }
        return data.bActive && data.bState;
    }

    private void Fail(string call, EVRInputError error) => Failure ??= new SteamVrFailure(call, error.ToString());
}
