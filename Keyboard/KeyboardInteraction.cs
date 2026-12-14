using System;
using System.Collections.Generic;
using System.Numerics;
using Vrime.Rime;
using Rect = System.Drawing.RectangleF;

namespace Vrime.Keyboard;

/// <summary>
/// Pointer hover, Shift/Caps latches, press feedback, backspace auto-repeat and key activation, independent of
/// drawing. The owner publishes the current targets with <see cref="SetTargets"/>.
/// </summary>
internal sealed class KeyboardInteraction
{
    internal const int PointerCount = 3;
    internal const int PressDurationMs = 120, RepeatDelayMs = 450, RepeatIntervalMs = 75;

    private readonly IKeyboardHost _host;
    private readonly Func<long> _clock;
    private readonly Vector2?[] _points = new Vector2?[PointerCount];
    private readonly KeyboardTarget[] _hover = new KeyboardTarget[PointerCount];
    private readonly List<(Rect Bounds, long Until)> _flashes = new(PointerCount);
    private IReadOnlyList<KeyboardTarget> _targets = Array.Empty<KeyboardTarget>();
    private bool _switcher;
    private int _repeatPointer = -1;
    private KeyboardTarget _repeatTarget;
    private long _nextRepeat;
    private (bool Copy, bool Paste, bool Send, bool Composing) _availability;
    private bool _dirty = true;

    internal KeyboardInteraction(IKeyboardHost host, Func<long> clock = null)
    {
        _host = host;
        _clock = clock ?? (() => Environment.TickCount64);
    }

    internal event Action HideRequested;
    internal event Action KeyActivated;

    internal bool Shift { get; private set; }
    internal bool Caps { get; private set; }

    /// <summary>
    /// Maps a surface point inside the message target to a text index, or a negative value when the displayed
    /// text no longer matches the message.
    /// </summary>
    internal Func<float, float, int> MessageHitTest { get; set; }

    internal int PressCount => _flashes.Count;
    internal Rect PressBounds(int index) => _flashes[index].Bounds;

    internal bool IsHovered(KeyboardTarget target)
    {
        foreach (var hover in _hover)
            if (ReferenceEquals(hover, target)) return true;
        return false;
    }

    /// <summary>Whether a Shift or Caps latch makes this character key produce its shifted character.</summary>
    internal bool UseAlternate(KeyDef key) => Shift ^ (Caps && char.IsAsciiLetter(key.Char));

    internal bool IsEnabled(KeyboardTarget target) => target.Kind switch
    {
        TargetKind.Key => target.Key.Kind switch
        {
            KeyKind.Copy => _host.MessageLength > 0,
            KeyKind.Paste => _host.CanPaste,
            KeyKind.Send => _host.CanSend,
            _ => true,
        },
        TargetKind.Message => !_host.IsComposing,
        _ => true,
    };

    /// <summary>
    /// Publishes the targets, in hit-test priority. The list is read in place: after mutating it, call this again.
    /// </summary>
    internal void SetTargets(IReadOnlyList<KeyboardTarget> targets, bool switcher)
    {
        if (_switcher != switcher) _flashes.Clear();
        _targets = targets;
        _switcher = switcher;
        Rehit();
        _dirty = true;
    }

    /// <param name="uv">Overlay-style coordinates (origin bottom-left, 0..1), or null when the pointer left.</param>
    internal void SetPointer(int id, Vector2? uv) =>
        MovePointer(id, uv is { } p ? new Vector2(p.X * KeyboardGeometry.Width, (1 - p.Y) * KeyboardGeometry.Height) : null);

    /// <param name="point">Surface pixels (origin top-left), or null when the pointer left.</param>
    internal void MovePointer(int id, Vector2? point)
    {
        if (_points[id] == point) return;
        _points[id] = point;
        var hit = Hit(point);
        if (ReferenceEquals(hit, _hover[id])) return;
        if (_repeatPointer == id) CancelRepeat();
        _hover[id] = hit;
        _dirty = true;
    }

    /// <returns>True if the press did something (the caller gives haptic feedback).</returns>
    internal bool Press(int id)
    {
        if (_points[id] is not { } point || _host.InSwitcher != _switcher) return false;
        var target = Hit(point);
        if (target == null) return false;
        if (target.SnapshotVersion != KeyboardTarget.Unbound && target.SnapshotVersion != _host.SnapshotVersion)
            return false;

        if (target.Kind == TargetKind.Message)
        {
            int index = MessageHitTest?.Invoke(point.X, point.Y) ?? -1;
            if (index < 0) return false;
            _host.PlaceCaret(index);
            return true;
        }

        if (_repeatPointer == id) CancelRepeat();
        _flashes.Add((target.Bounds, _clock() + PressDurationMs));
        _dirty = true;
        if (target.Key is { Kind: KeyKind.Keysym, Keysym: RimeKeys.BackSpace })
        {
            _repeatPointer = id;
            _repeatTarget = target;
            _nextRepeat = _clock() + RepeatDelayMs;
            if (!_host.Backspace()) return false;
        }
        else Activate(target);
        KeyActivated?.Invoke();
        return true;
    }

    internal void Release(int id)
    {
        if (_repeatPointer == id) CancelRepeat();
    }

    /// <returns>The pointer that deleted text, or null if nothing was deleted.</returns>
    internal int? RepeatBackspace()
    {
        if (_repeatPointer < 0) return null;
        if (_host.InSwitcher != _switcher || (_host.Caret == 0 && !_host.IsComposing))
        {
            CancelRepeat();
            return null;
        }
        long now = _clock();
        if (now < _nextRepeat) return null;
        _nextRepeat = now + RepeatIntervalMs;
        if (!_host.Backspace()) return null;
        KeyActivated?.Invoke();
        return _repeatPointer;
    }

    /// <summary>Expires press feedback and re-evaluates availability; true if anything visible changed.</summary>
    internal bool Update()
    {
        long now = _clock();
        while (_flashes.Count > 0 && _flashes[0].Until <= now)
        {
            _flashes.RemoveAt(0);
            _dirty = true;
        }
        var availability = (_host.MessageLength > 0, _host.CanPaste, _host.CanSend, _host.IsComposing);
        if (availability != _availability)
        {
            _availability = availability;
            Rehit();
            _dirty = true;
        }
        bool changed = _dirty;
        _dirty = false;
        return changed;
    }

    private void CancelRepeat()
    {
        _repeatPointer = -1;
        _repeatTarget = null;
    }

    private void Rehit()
    {
        for (int i = 0; i < PointerCount; i++) _hover[i] = Hit(_points[i]);
        if (_repeatPointer >= 0 && !ReferenceEquals(_hover[_repeatPointer], _repeatTarget)) CancelRepeat();
    }

    private KeyboardTarget Hit(Vector2? point)
    {
        if (point is not { } p) return null;
        for (int i = 0; i < _targets.Count; i++)
        {
            var target = _targets[i];
            if (target.Bounds.Contains(p.X, p.Y) && IsEnabled(target)) return target;
        }
        return null;
    }

    private void Activate(KeyboardTarget target)
    {
        switch (target.Kind)
        {
            case TargetKind.Candidate: _host.SelectCandidate(target.Index); break;
            case TargetKind.PageUp: _host.HandleKey(RimeKeys.PageUp, 0); break;
            case TargetKind.PageDown: _host.HandleKey(RimeKeys.PageDown, 0); break;
            case TargetKind.Cancel: _host.HandleKey(RimeKeys.Escape, 0); break;
            case TargetKind.Key: ActivateKey(target.Key); break;
        }
    }

    private void ActivateKey(KeyDef key)
    {
        switch (key.Kind)
        {
            case KeyKind.Char:
                _host.HandleKey(UseAlternate(key) ? key.ShiftChar : key.Char, Shift ? RimeKeys.ShiftMask : 0);
                Shift = false;
                break;
            case KeyKind.Switcher:
                Shift = false;
                _host.OpenSwitcher();
                break;
            case KeyKind.Keysym:
                bool shiftTab = key.Keysym == RimeKeys.Tab && Shift;
                _host.HandleKey(key.Keysym, shiftTab ? RimeKeys.ShiftMask : 0);
                if (shiftTab) Shift = false;
                break;
            case KeyKind.CapsLock: Caps = !Caps; break;
            case KeyKind.Shift: Shift = !Shift; break;
            case KeyKind.AsciiToggle: _host.ToggleAsciiMode(); break;
            case KeyKind.Copy: _host.CopyMessage(); break;
            case KeyKind.Paste: _host.PasteMessage(); break;
            case KeyKind.Send: _host.SendMessage(); break;
            case KeyKind.Clear: _host.ClearMessage(); break;
            case KeyKind.Hide: HideRequested?.Invoke(); break;
        }
    }
}
