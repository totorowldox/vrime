using System;
using System.Collections.Generic;
using Rect = System.Drawing.RectangleF;

namespace Vrime.Keyboard;

internal enum TargetKind { Key, Candidate, PageUp, PageDown, Cancel, Message }

/// <summary>A rectangle on the keyboard surface and what activating it means.</summary>
internal sealed class KeyboardTarget
{
    /// <summary>Marks targets that do not depend on a Rime snapshot.</summary>
    internal const int Unbound = -1;

    internal readonly Rect Bounds;
    internal readonly TargetKind Kind;
    /// <summary>Set for <see cref="TargetKind.Key"/>.</summary>
    internal readonly KeyDef Key;
    /// <summary>Page-relative candidate index for <see cref="TargetKind.Candidate"/>.</summary>
    internal readonly int Index;
    /// <summary>
    /// Snapshot version the target was built from, or <see cref="Unbound"/>. A bound target is stale, and ignored by
    /// interaction, once the engine has produced a newer snapshot.
    /// </summary>
    internal readonly int SnapshotVersion;

    internal KeyboardTarget(Rect bounds, TargetKind kind, KeyDef key = null, int index = 0, int snapshotVersion = Unbound)
    {
        Bounds = bounds;
        Kind = kind;
        Key = key;
        Index = index;
        SnapshotVersion = snapshotVersion;
    }
}

/// <summary>Pure layout of the 1280×640 keyboard surface, shared by interaction and rendering.</summary>
internal static class KeyboardGeometry
{
    internal const int Width = 1280, Height = 640;
    internal const float Margin = 16, Gap = 6, Corner = 6;
    internal const float KeyTop = 192, KeyHeight = 74.4f;
    internal const float ClipboardWidth = 120, ClipboardLeft = Width - Margin - 2 * ClipboardWidth - Gap;
    internal const float TextWidth = ClipboardLeft - Gap - Margin;
    internal const float CandidateTop = 126, CandidateHeight = 60, CandidateRight = 1140, CandidatePadding = 24;

    internal static readonly Rect PreeditClip = new(Margin, 76, TextWidth, 48);
    /// <summary>Message area while idle; while composing, only <see cref="ComposingMessageBounds"/> is drawn.</summary>
    internal static readonly Rect MessageBounds = new(Margin, Margin, TextWidth, 100);
    internal static readonly Rect ComposingMessageBounds = new(Margin, Margin, TextWidth, 50);

    internal static readonly Rect PageUpBounds = new(1146, CandidateTop, 56, CandidateHeight);
    internal static readonly Rect PageDownBounds = new(1208, CandidateTop, 56, CandidateHeight);
    internal static readonly Rect SwitcherCancelBounds = new(1064, 14, 200, 68);
    internal static readonly Rect SwitcherPreviousBounds = new(16, 550, 610, 74);
    internal static readonly Rect SwitcherNextBounds = new(654, 550, 610, 74);

    /// <summary>Message area, then the key rows, clipboard buttons and Del; none overlap.</summary>
    internal static readonly KeyboardTarget MessageTarget = new(MessageBounds, TargetKind.Message);
    internal static readonly IReadOnlyList<KeyboardTarget> FixedTargets = BuildFixed();

    private static KeyboardTarget[] BuildFixed()
    {
        var targets = new List<KeyboardTarget>();
        float unit = (Width - 2 * Margin + Gap) / KeyboardLayout.RowUnits;
        float y = KeyTop;
        foreach (var row in KeyboardLayout.Rows)
        {
            float x = Margin;
            foreach (var key in row)
            {
                targets.Add(new KeyboardTarget(new Rect(x, y, key.Width * unit - Gap, KeyHeight), TargetKind.Key, key));
                x += key.Width * unit;
            }
            y += KeyHeight + Gap;
        }
        targets.Add(new KeyboardTarget(new Rect(ClipboardLeft, 56, ClipboardWidth, 64), TargetKind.Key, KeyboardLayout.CopyKey));
        targets.Add(new KeyboardTarget(new Rect(ClipboardLeft + ClipboardWidth + Gap, 56, ClipboardWidth, 64),
            TargetKind.Key, KeyboardLayout.PasteKey));
        targets.Add(new KeyboardTarget(new Rect(ClipboardLeft, 6, ClipboardWidth, 44), TargetKind.Key, KeyboardLayout.DeleteKey));
        return targets.ToArray();
    }

    /// <summary>Places the next candidate of the editor's candidate bar; false if it no longer fits.</summary>
    internal static bool TryPlaceCandidate(ref float x, float labelWidth, out Rect bounds)
    {
        float width = labelWidth + CandidatePadding;
        bounds = new Rect(x, CandidateTop, width, CandidateHeight);
        if (x + width > CandidateRight) return false;
        x += width + Gap;
        return true;
    }

    internal static int SwitcherColumns(int count) => count <= 6 ? 1 : 2;

    /// <summary>Cell of the <paramref name="index"/>th schema or option in the switcher's column-major grid.</summary>
    internal static Rect SwitcherCell(int index, int count)
    {
        int columns = SwitcherColumns(count);
        int rows = Math.Max(1, (count + columns - 1) / columns);
        float height = 446f / rows, width = (Width - 2 * Margin + Gap) / columns;
        return new Rect(Margin + index / rows * width, 96 + index % rows * height, width - Gap, height - Gap);
    }
}
