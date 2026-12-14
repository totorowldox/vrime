using System.Collections.Generic;
using System.Numerics;
using Vrime.Keyboard;
using Vrime.Rime;
using Rect = System.Drawing.RectangleF;

namespace Vrime.Tests;

internal static class InteractionTests
{
    private sealed class Host : IKeyboardHost
    {
        public readonly List<string> Log = new();
        public int Caret { get; set; } = 3;
        public int MessageLength { get; set; } = 3;
        public bool IsComposing { get; set; }
        public bool InSwitcher { get; set; }
        public bool CanSend { get; set; } = true;
        public bool CanPaste { get; set; } = true;
        public int SnapshotVersion { get; set; } = 1;

        public void HandleKey(int keysym, int mask) => Log.Add($"key:{keysym:x}:{mask}");
        public bool Backspace()
        {
            HandleKey(RimeKeys.BackSpace, 0);
            return Caret > 0 || IsComposing;
        }
        public void OpenSwitcher() => Log.Add("switcher");
        public void ToggleAsciiMode() => Log.Add("ascii");
        public void CopyMessage() => Log.Add("copy");
        public void PasteMessage() => Log.Add("paste");
        public void SendMessage() => Log.Add("send");
        public void ClearMessage() => Log.Add("clear");
        public void SelectCandidate(int index) => Log.Add($"select:{index}");
        public void PlaceCaret(int index) => Log.Add($"caret:{index}");

        public string Take()
        {
            var text = string.Join(",", Log);
            Log.Clear();
            return text;
        }
    }

    private sealed class Rig
    {
        public readonly Host Host = new();
        public readonly KeyboardInteraction Ui;
        public readonly List<KeyboardTarget> Targets = new();
        public long Now = 1000;

        public Rig()
        {
            Ui = new KeyboardInteraction(Host, () => Now);
            Targets.Add(KeyboardGeometry.MessageTarget);
            Targets.AddRange(KeyboardGeometry.FixedTargets);
            Ui.SetTargets(Targets, false);
            Ui.Update();
        }

        public static Vector2 Center(KeyboardTarget target) =>
            new(target.Bounds.X + target.Bounds.Width / 2, target.Bounds.Y + target.Bounds.Height / 2);

        public KeyboardTarget Find(KeyKind kind) => Targets.Find(t => t.Key?.Kind == kind);
        public KeyboardTarget Char(char c) => Targets.Find(t => t.Key?.Kind == KeyKind.Char && t.Key.Char == c);
        public KeyboardTarget Sym(int keysym) => Targets.Find(t => t.Key?.Kind == KeyKind.Keysym && t.Key.Keysym == keysym);

        public bool Tap(KeyboardTarget target, int pointer = 0)
        {
            Ui.MovePointer(pointer, Center(target));
            bool pressed = Ui.Press(pointer);
            Ui.Release(pointer);
            return pressed;
        }

        public bool Down(KeyboardTarget target, int pointer = 0)
        {
            Ui.MovePointer(pointer, Center(target));
            return Ui.Press(pointer);
        }
    }

    internal static void Run()
    {
        Modifiers();
        Activation();
        Availability();
        Repeat();
        StaleTargets();
        Feedback();
        Geometry();
    }

    private static void Modifiers()
    {
        var rig = new Rig();
        var shift = rig.Find(KeyKind.Shift);
        var caps = rig.Find(KeyKind.CapsLock);

        // Shift is one-shot and only affects the next character.
        rig.Tap(shift);
        Check.True(rig.Ui.Shift);
        rig.Tap(rig.Char('a'));
        Check.Equal("key:41:1", rig.Host.Take());
        Check.True(!rig.Ui.Shift);
        rig.Tap(rig.Char('a'));
        Check.Equal("key:61:0", rig.Host.Take());

        // Pressing Shift twice cancels it.
        rig.Tap(shift);
        rig.Tap(shift);
        Check.True(!rig.Ui.Shift);

        // Caps shifts letters but not digits, and stays latched; no Shift mask is sent for it.
        rig.Tap(caps);
        rig.Tap(rig.Char('a'));
        rig.Tap(rig.Char('1'));
        rig.Tap(rig.Char('a'));
        Check.Equal("key:41:0,key:31:0,key:41:0", rig.Host.Take());
        Check.True(rig.Ui.Caps);

        // Shift on top of Caps cancels the shifted letter, keeps the Shift mask and only consumes Shift.
        rig.Tap(shift);
        rig.Tap(rig.Char('a'));
        Check.Equal("key:61:1", rig.Host.Take());
        Check.True(rig.Ui.Caps && !rig.Ui.Shift);

        // Shift turns symbols into their shifted character even with Caps.
        rig.Tap(shift);
        rig.Tap(rig.Char('1'));
        Check.Equal("key:21:1", rig.Host.Take());
        rig.Tap(caps);
        Check.True(!rig.Ui.Caps);

        // Shift+Tab is consumed by Tab; other keysyms leave Shift armed and carry no mask.
        rig.Tap(shift);
        rig.Tap(rig.Sym(RimeKeys.BackSpace));
        Check.Equal("key:ff08:0", rig.Host.Take());
        Check.True(rig.Ui.Shift);
        rig.Tap(rig.Sym(RimeKeys.Tab));
        Check.Equal("key:ff09:1", rig.Host.Take());
        Check.True(!rig.Ui.Shift);
        rig.Tap(rig.Sym(RimeKeys.Tab));
        Check.Equal("key:ff09:0", rig.Host.Take());

        // The Rime key is a semantic action, never a synthesized function key, and drops Shift.
        rig.Tap(shift);
        rig.Tap(rig.Find(KeyKind.Switcher));
        Check.Equal("switcher", rig.Host.Take());
        Check.True(!rig.Ui.Shift);
    }

    private static void Activation()
    {
        var rig = new Rig();
        int hidden = 0;
        rig.Ui.HideRequested += () => hidden++;
        rig.Tap(rig.Find(KeyKind.Hide));
        Check.Equal(1, hidden);
        Check.Equal("", rig.Host.Take());

        rig.Tap(rig.Find(KeyKind.AsciiToggle));
        rig.Tap(rig.Find(KeyKind.Clear));
        rig.Tap(rig.Find(KeyKind.Copy));
        rig.Tap(rig.Find(KeyKind.Paste));
        rig.Tap(rig.Find(KeyKind.Send));
        rig.Tap(rig.Sym(RimeKeys.Delete));
        Check.Equal("ascii,clear,copy,paste,send,key:ffff:0", rig.Host.Take());

        // Pointer coordinates use overlay UVs: origin at the bottom left.
        var key = rig.Char('q');
        var center = Rig.Center(key);
        rig.Ui.SetPointer(1, new Vector2(center.X / KeyboardGeometry.Width, 1 - center.Y / KeyboardGeometry.Height));
        Check.True(rig.Ui.IsHovered(key));
        Check.True(rig.Ui.Press(1));
        Check.Equal("key:71:0", rig.Host.Take());

        // No pointer, or a pointer over empty space, does nothing.
        Check.True(!rig.Ui.Press(2));
        rig.Ui.MovePointer(2, new Vector2(1, 639));
        Check.True(!rig.Ui.Press(2));
        rig.Ui.SetPointer(1, null);
        Check.True(!rig.Ui.Press(1));
        Check.Equal("", rig.Host.Take());

        // A stale layout from before the engine entered the switcher receives no key.
        rig.Host.InSwitcher = true;
        Check.True(!rig.Tap(rig.Char('a')));
        Check.Equal("", rig.Host.Take());
    }

    private static void Availability()
    {
        var rig = new Rig();
        var send = rig.Find(KeyKind.Send);
        var copy = rig.Find(KeyKind.Copy);
        var paste = rig.Find(KeyKind.Paste);

        rig.Host.CanSend = false;
        rig.Host.MessageLength = 0;
        rig.Host.CanPaste = false;
        Check.True(rig.Ui.Update());
        Check.True(!rig.Tap(send) && !rig.Tap(copy) && !rig.Tap(paste));
        Check.True(!rig.Ui.IsHovered(send));
        Check.Equal("", rig.Host.Take());

        // Becoming available without any pointer movement (e.g. the send throttle expiring) enables hover and presses.
        rig.Ui.MovePointer(0, Rig.Center(send));
        rig.Host.CanSend = true;
        Check.True(rig.Ui.Update());
        Check.True(rig.Ui.IsHovered(send));
        Check.True(rig.Ui.Press(0));
        Check.Equal("send", rig.Host.Take());

        // And the other way round: hover is dropped when the button becomes unavailable.
        rig.Host.CanSend = false;
        Check.True(rig.Ui.Update());
        Check.True(!rig.Ui.IsHovered(send));
        Check.True(!rig.Ui.Press(0));
        Check.Equal("", rig.Host.Take());

        // Press itself re-checks availability even if the owner has not called Update yet.
        rig.Host.CanSend = true;
        rig.Ui.Update();
        rig.Ui.MovePointer(0, Rig.Center(send));
        rig.Host.CanSend = false;
        Check.True(!rig.Ui.Press(0));

        rig.Host.CanPaste = true;
        rig.Host.MessageLength = 2;
        Check.True(rig.Tap(copy) && rig.Tap(paste));
        Check.Equal("copy,paste", rig.Host.Take());

        // The message area is inert while composing.
        rig.Ui.MessageHitTest = (_, _) => 4;
        rig.Host.IsComposing = true;
        Check.True(!rig.Tap(KeyboardGeometry.MessageTarget));
        rig.Host.IsComposing = false;
        rig.Ui.Update();
        Check.True(rig.Tap(KeyboardGeometry.MessageTarget));
        Check.Equal("caret:4", rig.Host.Take());
        rig.Ui.MessageHitTest = (_, _) => -1;
        Check.True(!rig.Tap(KeyboardGeometry.MessageTarget));
        Check.Equal("", rig.Host.Take());
    }

    private static void Repeat()
    {
        var rig = new Rig();
        var back = rig.Sym(RimeKeys.BackSpace);
        const string bs = "key:ff08:0";

        Check.True(rig.Down(back));
        Check.Equal(bs, rig.Host.Take());
        rig.Now += KeyboardInteraction.RepeatDelayMs - 1;
        Check.True(rig.Ui.RepeatBackspace() == null);
        Check.Equal("", rig.Host.Take());
        rig.Now += 1;
        Check.Equal<int?>(0, rig.Ui.RepeatBackspace());
        Check.Equal(bs, rig.Host.Take());
        Check.True(rig.Ui.RepeatBackspace() == null);
        Check.Equal("", rig.Host.Take());
        rig.Now += KeyboardInteraction.RepeatIntervalMs;
        Check.Equal<int?>(0, rig.Ui.RepeatBackspace());
        Check.Equal(bs, rig.Host.Take());

        // Releasing another pointer does not stop it; releasing the owner does.
        rig.Ui.Release(1);
        rig.Now += KeyboardInteraction.RepeatIntervalMs;
        Check.Equal<int?>(0, rig.Ui.RepeatBackspace());
        Check.Equal(bs, rig.Host.Take());
        rig.Ui.Release(0);
        rig.Now += 10 * KeyboardInteraction.RepeatIntervalMs;
        Check.True(rig.Ui.RepeatBackspace() == null);
        Check.Equal("", rig.Host.Take());

        // Sliding off the key or off the surface cancels it, and it does not resume on return.
        rig.Down(back);
        rig.Host.Take();
        rig.Ui.MovePointer(0, Rig.Center(rig.Char('q')));
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        Check.True(rig.Ui.RepeatBackspace() == null);
        Check.Equal("", rig.Host.Take());
        rig.Down(back);
        rig.Host.Take();
        rig.Ui.MovePointer(0, null);
        rig.Ui.MovePointer(0, Rig.Center(back));
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        rig.Ui.RepeatBackspace();
        Check.Equal("", rig.Host.Take());

        // Moving within the key does not cancel it.
        rig.Down(back);
        rig.Host.Take();
        rig.Ui.MovePointer(0, new Vector2(back.Bounds.X + 2, back.Bounds.Y + 2));
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        rig.Ui.RepeatBackspace();
        Check.Equal(bs, rig.Host.Take());
        rig.Ui.Release(0);

        // An empty message ends the repeat for good, unless composing.
        rig.Down(back);
        rig.Host.Take();
        rig.Host.Caret = 0;
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        Check.True(rig.Ui.RepeatBackspace() == null);
        Check.Equal("", rig.Host.Take());
        rig.Host.Caret = 5;
        rig.Now += 10 * KeyboardInteraction.RepeatIntervalMs;
        rig.Ui.RepeatBackspace();
        Check.Equal("", rig.Host.Take());
        rig.Host.Caret = 0;
        rig.Host.IsComposing = true;
        rig.Down(back);
        rig.Host.Take();
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        Check.Equal<int?>(0, rig.Ui.RepeatBackspace());
        Check.Equal(bs, rig.Host.Take());
        rig.Ui.Release(0);
        rig.Host.IsComposing = false;
        rig.Host.Caret = 5;

        // A second pointer takes over the repeat; the first pointer's release no longer matters.
        rig.Down(back, 0);
        rig.Down(back, 1);
        rig.Host.Take();
        rig.Ui.Release(0);
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        Check.Equal<int?>(1, rig.Ui.RepeatBackspace());
        Check.Equal(bs, rig.Host.Take());
        rig.Ui.Release(1);

        // Sliding to another key and pressing it cancels the repeat of the previous one.
        rig.Down(back);
        rig.Ui.MovePointer(0, Rig.Center(rig.Sym(RimeKeys.Space)));
        rig.Ui.Press(0);
        rig.Host.Take();
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        rig.Ui.RepeatBackspace();
        Check.Equal("", rig.Host.Take());

        // Losing the target (layout swap, stale switcher state) cancels it.
        rig.Down(back);
        rig.Host.Take();
        rig.Ui.SetTargets(new List<KeyboardTarget>(), true);
        rig.Host.InSwitcher = true;
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        rig.Ui.RepeatBackspace();
        Check.Equal("", rig.Host.Take());
        rig.Host.InSwitcher = false;
        rig.Ui.SetTargets(rig.Targets, false);
        rig.Down(back);
        rig.Host.Take();
        rig.Host.InSwitcher = true;
        rig.Now += KeyboardInteraction.RepeatDelayMs;
        rig.Ui.RepeatBackspace();
        Check.Equal("", rig.Host.Take());
    }

    private static void StaleTargets()
    {
        var rig = new Rig();
        var third = new KeyboardTarget(new Rect(16, 126, 100, 60), TargetKind.Candidate, index: 2, snapshotVersion: 5);
        var page = new KeyboardTarget(new Rect(1146, 126, 56, 60), TargetKind.PageDown, snapshotVersion: 5);
        rig.Targets.Add(third);
        rig.Targets.Add(page);
        rig.Ui.SetTargets(rig.Targets, false);

        rig.Host.SnapshotVersion = 5;
        Check.True(rig.Tap(third));
        Check.Equal("select:2", rig.Host.Take());
        Check.True(rig.Tap(page));
        Check.Equal("key:ff56:0", rig.Host.Take());

        // Rime produced a new page before the view rebuilt: the old index could name a different candidate.
        rig.Host.SnapshotVersion = 6;
        Check.True(!rig.Tap(third));
        Check.True(!rig.Tap(page));
        Check.Equal("", rig.Host.Take());

        // Switcher cancel is Escape only while that very switcher is still showing.
        var cancel = new KeyboardTarget(KeyboardGeometry.SwitcherCancelBounds, TargetKind.Cancel, snapshotVersion: 7);
        rig.Ui.SetTargets(new List<KeyboardTarget> { cancel }, true);
        rig.Host.InSwitcher = true;
        rig.Host.SnapshotVersion = 7;
        Check.True(rig.Tap(cancel));
        Check.Equal("key:ff1b:0", rig.Host.Take());
        rig.Host.InSwitcher = false;
        Check.True(!rig.Tap(cancel));
        rig.Host.InSwitcher = true;
        rig.Host.SnapshotVersion = 8;
        Check.True(!rig.Tap(cancel));
        Check.Equal("", rig.Host.Take());
    }

    private static void Feedback()
    {
        var rig = new Rig();
        int clicks = 0;
        rig.Ui.KeyActivated += () => clicks++;
        Check.True(!rig.Ui.Update());

        // Hover and press feedback request redraws, and press feedback expires.
        var key = rig.Char('a');
        rig.Ui.MovePointer(0, Rig.Center(key));
        Check.True(rig.Ui.Update());
        Check.True(!rig.Ui.Update());
        Check.Equal(0, clicks);
        Check.True(rig.Ui.Press(0));
        Check.Equal(1, clicks);
        Check.Equal(1, rig.Ui.PressCount);
        Check.Equal(key.Bounds, rig.Ui.PressBounds(0));
        Check.True(rig.Ui.Update());
        rig.Now += KeyboardInteraction.PressDurationMs - 1;
        Check.True(!rig.Ui.Update());
        Check.Equal(1, rig.Ui.PressCount);
        rig.Now += 1;
        Check.True(rig.Ui.Update());
        Check.Equal(0, rig.Ui.PressCount);
        Check.True(!rig.Ui.Update());

        // Latch changes are visible changes.
        var caps = rig.Find(KeyKind.CapsLock);
        rig.Tap(caps);
        Check.Equal(2, clicks);
        Check.True(rig.Ui.Update());
        rig.Now += KeyboardInteraction.PressDurationMs;
        Check.True(rig.Ui.Update());

        // Switching layouts drops feedback and hover that belong to the old one.
        rig.Ui.Press(0);
        Check.Equal(1, rig.Ui.PressCount);
        Check.True(rig.Ui.IsHovered(caps));
        rig.Ui.SetTargets(new List<KeyboardTarget>(), true);
        Check.Equal(0, rig.Ui.PressCount);
        Check.True(!rig.Ui.IsHovered(caps));

        rig.Host.CanSend = false;
        rig.Ui.SetTargets(rig.Targets, false);
        Check.True(!rig.Tap(rig.Find(KeyKind.Send)));
        Check.Equal(3, clicks);
    }

    private static void Geometry()
    {
        // Key rows are laid out without overlap and fit on the surface.
        var surface = new Rect(0, 0, KeyboardGeometry.Width, KeyboardGeometry.Height);
        var targets = new List<KeyboardTarget>(KeyboardGeometry.FixedTargets) { KeyboardGeometry.MessageTarget };
        for (int i = 0; i < targets.Count; i++)
        {
            Check.True(surface.Contains(targets[i].Bounds));
            for (int j = i + 1; j < targets.Count; j++)
                Check.True(!targets[i].Bounds.IntersectsWith(targets[j].Bounds));
        }

        // The candidate bar skips an overlong candidate without advancing, and still fits later short ones.
        float x = 16;
        Check.True(KeyboardGeometry.TryPlaceCandidate(ref x, 100, out var first));
        Check.Equal(16f, first.X);
        float after = x;
        Check.True(!KeyboardGeometry.TryPlaceCandidate(ref x, 2000, out _));
        Check.Equal(after, x);
        Check.True(KeyboardGeometry.TryPlaceCandidate(ref x, 40, out var next));
        Check.True(next.X >= first.Right);

        // Switcher cells stay inside the surface for any page size and do not overlap.
        for (int count = 1; count <= 30; count++)
        {
            var cells = new List<Rect>();
            for (int i = 0; i < count; i++)
            {
                var cell = KeyboardGeometry.SwitcherCell(i, count);
                Check.True(surface.Contains(cell));
                foreach (var other in cells) Check.True(!cell.IntersectsWith(other));
                Check.True(!cell.IntersectsWith(KeyboardGeometry.SwitcherCancelBounds));
                Check.True(!cell.IntersectsWith(KeyboardGeometry.SwitcherPreviousBounds));
                cells.Add(cell);
            }
        }
    }
}
