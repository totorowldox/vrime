using Valve.VR;

namespace Vrime.Overlay;

// One instance per hand. A press belongs to whoever had priority before it began.
internal struct TriggerCapture
{
    private enum State { AwaitRelease, Free, Hovering, Held }
    private State _state;
    private long? _lostAt;
    private bool _clicked;

    internal bool Captured => _state is State.Hovering or State.Held;
    internal bool Pressed { get; private set; }
    internal bool Down => _clicked;
    internal int Priority(bool allowed) => allowed && Captured ? OpenVR.k_nActionSetOverlayGlobalPriorityMin : 0;

    internal void Leave()
    {
        if (_state == State.Hovering) _state = State.Free;
    }

    // An inactive sample is not a release. Tolerate a brief binding/tracking gap,
    // but don't keep priority forever if a controller has gone away.
    internal void Update(bool allowed, bool dashboard, bool hover, bool? click, float pull, long now, bool tracked = true)
    {
        Pressed = false;
        if (dashboard)
        {
            this = default;
            return;
        }
        if (!allowed && Captured) _state = State.Free;
        if (click == null || !tracked)
        {
            _lostAt ??= now;
            if (now - _lostAt.Value >= 100) this = default;
            return;
        }
        _lostAt = null;
        bool down = click.Value;
        bool released = !down && pull <= 0.05f;
        if (released)
        {
            _state = allowed && hover ? State.Hovering : State.Free;
        }
        else if (Captured)
        {
            _state = State.Held;
        }
        else if (allowed)
        {
            // Entered the keyboard with an existing game interaction, even a half-pull.
            _state = State.AwaitRelease;
        }
        Pressed = hover && down && !_clicked && _state != State.AwaitRelease;
        _clicked = down;
    }
}
