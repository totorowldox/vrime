using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vrime.Output;
using Vrime.Rime;

namespace Vrime.Keyboard;

public sealed class KeyboardView
{
    public const int Width = 1280, Height = 640;
    private const double Margin = 16, Gap = 6;
    private const double Corner = 6;
    private static readonly Typeface Font = new(new FontFamily(
        "Segoe UI, Microsoft YaHei UI, Microsoft JhengHei UI, Yu Gothic UI, Segoe UI Symbol, Segoe UI Emoji"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static Brush Solid(uint rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush Background = Solid(0x1e1f24), Normal = Solid(0x33353c), Special = Solid(0x2a2c33),
        Accent = Solid(0x3b6fd8), Disabled = Solid(0x26272c), Foreground = Solid(0xe8e8ec), Dim = Solid(0x9a9ca6),
        Preedit = Solid(0x8fb4ff), Warning = Solid(0xff6b6b);

    private const int PressDurationMs = 120;
    private const double ClipboardWidth = 120;
    private const double ClipboardLeft = Width - Margin - 2 * ClipboardWidth - Gap;
    private const double TextWidth = ClipboardLeft - Gap - Margin;
    private static readonly RectangleGeometry PreeditClip = new(new Rect(Margin, 76, TextWidth, 48));
    private readonly List<(Rect Bounds, long Until)> _presses = new(3);
    private double _caretX;

    private sealed record Button(Rect Bounds, FormattedText Label, Action Press, KeyDef Key = null,
        FormattedText Alternate = null, bool Highlight = false)
    {
        private DrawingGroup _normalDrawing, _alternateDrawing;

        public void DrawLabel(DrawingContext dc, bool alternate)
        {
            var text = alternate ? Alternate : Label;
            var origin = new Point(Bounds.X + (Bounds.Width - text.Width) / 2, Bounds.Y + (Bounds.Height - text.Height) / 2);
            if (Key == null)
            {
                dc.DrawText(text, origin);
                return;
            }
            // Fixed labels reuse glyph runs across hover, press and composition changes.
            ref var drawing = ref (alternate ? ref _alternateDrawing : ref _normalDrawing);
            if (drawing == null)
            {
                drawing = new DrawingGroup();
                using (var context = drawing.Open()) context.DrawText(text, origin);
                drawing.Freeze();
            }
            dc.DrawDrawing(drawing);
        }
    }

    private readonly List<Button> _buttons = new();
    private readonly int _fixedCount;
    private readonly Point?[] _points = new Point?[3];
    private readonly Button[] _hover = new Button[3];
    private const int RepeatDelayMs = 450, RepeatIntervalMs = 75;
    private int _backspacePointer = -1;
    private long _nextRepeat;
    private readonly VrimeController _controller;
    private readonly DrawingGroup _drawing = new();
    private DrawingVisual _visual;
    private RenderTargetBitmap _texture;
    private bool _textureDirty = true;
    private bool _shift, _caps, _canSend, _dirty = true;
    private int _revision = -1;
    private FormattedText _counter, _preedit, _status;
    private readonly Run _message = new();
    private readonly TextBlock _editor = new()
    {
        FontFamily = Font.FontFamily, FontSize = 34, Foreground = Foreground,
        TextWrapping = TextWrapping.Wrap, LineHeight = 50, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };
    private readonly VisualBrush _messageBrush;
    private readonly RectangleGeometry _messageClip = new();
    private Rect _messageCaret;
    private double _scroll;
    internal DrawingImage DesktopImage => new(_drawing);

    public RenderTargetBitmap Texture
    {
        get
        {
            if (_texture == null)
            {
                _texture = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                _visual = new DrawingVisual();
                using var context = _visual.RenderOpen();
                context.DrawDrawing(_drawing);
            }
            if (_textureDirty)
            {
                _texture.Render(_visual);
                _textureDirty = false;
            }
            return _texture;
        }
    }
    public event Action HideRequested;

    private static FormattedText Text(string label, int size, Brush brush = null) =>
        new(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush ?? Foreground, 1);

    public KeyboardView(VrimeController controller)
    {
        _controller = controller;
        _editor.Inlines.Add(_message);
        _messageBrush = new VisualBrush(_editor) { AutoLayoutContent = false, Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute };
        double unit = (Width - 2 * Margin + Gap) / KeyboardLayout.RowUnits;
        double y = 192;
        foreach (var row in KeyboardLayout.Rows)
        {
            double x = Margin;
            foreach (var key in row)
            {
                var rect = new Rect(x, y, key.Width * unit - Gap, 74.4);
                var label = key.Kind == KeyKind.Char ? Text(key.Char.ToString(), 34) : Text(key.Label, 28);
                var alternate = key.Kind switch
                {
                    KeyKind.Char => Text(key.ShiftChar.ToString(), 34),
                    KeyKind.AsciiToggle => Text("英", 28),
                    _ => null,
                };
                _buttons.Add(new Button(rect, label, () => OnKey(key), key, alternate));
                x += key.Width * unit;
            }
            y += 74.4 + Gap;
        }
        void AddClipboardButton(KeyKind kind, string label, double x)
        {
            var key = new KeyDef { Kind = kind, Label = label };
            _buttons.Add(new Button(new Rect(x, 56, ClipboardWidth, 64), Text(label, 28),
                () => OnKey(key), key, Text(label, 28, Dim)));
        }
        AddClipboardButton(KeyKind.Copy, "复制", ClipboardLeft);
        AddClipboardButton(KeyKind.Paste, "粘贴", ClipboardLeft + ClipboardWidth + Gap);
        _buttons.Add(new Button(new Rect(ClipboardLeft, 6, ClipboardWidth, 44), Text("Del", 24),
            () => _controller.HandleKey(RimeKeys.Delete, 0)));
        _fixedCount = _buttons.Count;
    }

    public void SetPointer(int id, Vector2? uv)
    {
        Point? next = uv is { } p ? new Point(p.X * Width, (1 - p.Y) * Height) : null;
        if (_points[id] == next) return;
        _points[id] = next;
        var hit = Hit(next);
        if (ReferenceEquals(hit, _hover[id])) return;
        Release(id);
        _dirty = true;
        _hover[id] = hit;
    }

    private bool IsDisabled(Button button) => button.Key?.Kind switch
    {
        KeyKind.Copy => _controller.MessageLength == 0,
        KeyKind.Paste => _controller.Engine.Snapshot.IsComposing,
        _ => false,
    };

    private Button Hit(Point? point)
    {
        if (point is { } p)
            foreach (var button in _buttons)
                if (button.Bounds.Contains(p) && !IsDisabled(button)) return button;
        return null;
    }

    public bool Press(int id)
    {
        if (_points[id] is { } point && _messageClip.Rect.Contains(point) && !_controller.Engine.Snapshot.IsComposing)
        {
            var local = new Point(point.X - Margin, point.Y - Margin + _scroll);
            var position = _editor.GetPositionFromPoint(local, true);
            if (position == null) return false;
            _controller.PlaceCaret(_message.ContentStart.GetOffsetToPosition(position));
            return true;
        }
        if (_hover[id] is not { } button || IsDisabled(button)) return false;
        if (button.Key?.Keysym == RimeKeys.BackSpace)
        {
            _backspacePointer = id;
            _nextRepeat = Environment.TickCount64 + RepeatDelayMs;
        }
        _presses.Add((button.Bounds, Environment.TickCount64 + PressDurationMs));
        button.Press();
        _dirty = true;
        return true;
    }

    internal void Release(int id)
    {
        if (_backspacePointer == id) _backspacePointer = -1;
    }

    internal void RepeatBackspace()
    {
        if (_backspacePointer < 0) return;
        if (_controller.Caret == 0 && !_controller.Engine.Snapshot.IsComposing)
        {
            _backspacePointer = -1;
            return;
        }
        long now = Environment.TickCount64;
        if (now < _nextRepeat) return;
        _nextRepeat = now + RepeatIntervalMs;
        _controller.HandleKey(RimeKeys.BackSpace, 0);
    }

    private bool UseAlternate(KeyDef key) => _shift ^ (_caps && char.IsAsciiLetter(key.Char));

    private void OnKey(KeyDef key)
    {
        switch (key.Kind)
        {
            case KeyKind.Char:
                _controller.HandleKey(UseAlternate(key) ? key.ShiftChar : key.Char, _shift ? RimeKeys.ShiftMask : 0);
                _shift = false;
                break;
            case KeyKind.Keysym:
                bool shiftTab = key.Keysym == RimeKeys.Tab && _shift;
                _controller.HandleKey(key.Keysym, shiftTab ? RimeKeys.ShiftMask : 0);
                if (shiftTab) _shift = false;
                break;
            case KeyKind.CapsLock: _caps = !_caps; break;
            case KeyKind.Shift: _shift = !_shift; break;
            case KeyKind.AsciiToggle: _controller.ToggleAsciiMode(); break;
            case KeyKind.Copy: _controller.CopyMessage(); break;
            case KeyKind.Paste: _controller.PasteMessage(); break;
            case KeyKind.Send: _controller.SendMessageToChatbox(); break;
            case KeyKind.Clear: _controller.ClearMessage(); break;
            case KeyKind.Hide: HideRequested?.Invoke(); break;
        }
    }

    private void LayoutMessage(bool composing)
    {
        // Use the same WPF layout for wrapping, pointer hits and caret coordinates.
        if (_message.Text != _controller.Message) _message.Text = _controller.Message;
        _editor.Measure(new Size(TextWidth - 2, double.PositiveInfinity));
        _editor.Arrange(new Rect(0, 0, TextWidth - 2, _editor.DesiredSize.Height));
        _editor.UpdateLayout();
        var position = _message.ContentStart.GetPositionAtOffset(_controller.Caret, LogicalDirection.Forward);
        var caret = position.GetCharacterRect(LogicalDirection.Forward);
        double height = composing ? 50 : 100;
        _scroll = Math.Clamp(_scroll, Math.Max(0, caret.Top + 50 - height), Math.Max(0, caret.Top));
        _scroll = Math.Min(_scroll, Math.Max(0, _editor.ActualHeight - height));
        _messageClip.Rect = new Rect(Margin, Margin, TextWidth, height);
        _messageBrush.Viewbox = new Rect(0, _scroll, TextWidth, height);
        _messageCaret = new Rect(Margin + caret.X, Margin + caret.Top - _scroll + 6, 2, 38);
    }

    private void RefreshContent()
    {
        var engine = _controller.Engine;
        var snap = engine.Snapshot;
        LayoutMessage(snap.Preedit.Length != 0);
        int length = _controller.MessageLength;
        _counter = Text($"{length}/{OscChatbox.MaxLength}", 24, length > OscChatbox.MaxLength ? Warning : Dim);
        _status = Text(engine.State == RimeEngineState.Ready ? $"{snap.SchemaName}   {_controller.OutputStatus}"
            : $"Rime: {engine.State}   {engine.Error ?? engine.LastNotification}", 20, Dim);
        _preedit = Text(snap.Preedit, 30, Preedit);
        _caretX = snap.CaretIndex == snap.Preedit.Length
            ? _preedit.WidthIncludingTrailingWhitespace
            : Text(snap.Preedit[..snap.CaretIndex], 30).WidthIncludingTrailingWhitespace;
        double x = Margin;
        _buttons.RemoveRange(_fixedCount, _buttons.Count - _fixedCount);
        for (int i = 0; i < Math.Min(10, snap.Candidates.Count); i++)
        {
            int index = i;
            var c = snap.Candidates[i];
            var label = Text(string.IsNullOrEmpty(c.Comment) ? $"{c.Label}. {c.Text}" : $"{c.Label}. {c.Text} {c.Comment}", 30);
            double width = label.Width + 24;
            if (x + width > 1140) continue;
            _buttons.Add(new Button(new Rect(x, 126, width, 60), label, () => _controller.SelectCandidate(index),
                Highlight: i == snap.HighlightedIndex));
            x += width + Gap;
        }
        if (snap.Candidates.Count > 0)
        {
            _buttons.Add(new Button(new Rect(1146, 126, 56, 60), Text("◀", 26), () => _controller.HandleKey(RimeKeys.PageUp, 0)));
            _buttons.Add(new Button(new Rect(1208, 126, 56, 60), Text("▶", 26), () => _controller.HandleKey(RimeKeys.PageDown, 0)));
        }
        for (int i = 0; i < _points.Length; i++) _hover[i] = Hit(_points[i]);
    }

    public bool Render()
    {
        if (_revision != _controller.Revision)
        {
            _revision = _controller.Revision;
            RefreshContent();
            _dirty = true;
        }
        long now = Environment.TickCount64;
        while (_presses.Count > 0 && _presses[0].Until <= now)
        {
            _presses.RemoveAt(0);
            _dirty = true;
        }
        if (!_dirty && _canSend == _controller.CanSend) return false;
        _dirty = false;
        _canSend = _controller.CanSend;
        using (var dc = _drawing.Open())
        {
            dc.DrawRectangle(Background, null, new Rect(0, 0, Width, Height));
            dc.DrawRectangle(_messageBrush, null, _messageClip.Rect);
            if (!_controller.Engine.Snapshot.IsComposing) dc.DrawRectangle(Preedit, null, _messageCaret);
            dc.DrawText(_counter, new Point(Width - Margin - _counter.Width, Margin));
            if (_preedit.Text.Length > 0)
            {
                // Scroll only the composition, keeping the caret visible and candidate targets fixed.
                double left = Math.Min(Margin, Margin + TextWidth - 2 - _caretX);
                dc.PushClip(PreeditClip);
                dc.DrawText(_preedit, new Point(left, 100 - _preedit.Height / 2));
                dc.DrawRectangle(Preedit, null, new Rect(left + _caretX, 84, 2, 32));
                dc.Pop();
            }
            dc.DrawText(_status, new Point(Margin, 609 - _status.Height / 2));
            foreach (var button in _buttons) DrawButton(dc, button);
            foreach (var press in _presses)
            {
                dc.PushOpacity(0.35);
                dc.DrawRoundedRectangle(Preedit, null, press.Bounds, Corner, Corner);
                dc.Pop();
                var underline = new Rect(press.Bounds.Left + Corner, press.Bounds.Bottom - 4, press.Bounds.Width - 2 * Corner, 4);
                dc.DrawRoundedRectangle(Preedit, null, underline, 2, 2);
            }
        }
        _textureDirty = true;
        return true;
    }

    private void DrawButton(DrawingContext dc, Button button)
    {
        var rect = button.Bounds;
        var kind = button.Key?.Kind;
        var brush = kind switch
        {
            KeyKind.Char => Normal,
            KeyKind.Copy or KeyKind.Paste when IsDisabled(button) => Disabled,
            KeyKind.Send => _canSend ? Accent : Disabled,
            KeyKind.Shift when _shift => Accent,
            KeyKind.CapsLock when _caps => Accent,
            _ => button.Highlight ? Accent : Special,
        };
        dc.DrawRoundedRectangle(brush, null, rect, Corner, Corner);
        foreach (var hit in _hover)
        {
            if (!ReferenceEquals(hit, button)) continue;
            dc.PushOpacity(0.18);
            dc.DrawRoundedRectangle(Brushes.White, null, rect, Corner, Corner);
            dc.Pop();
            break;
        }
        bool alternate = kind switch
        {
            KeyKind.Char => UseAlternate(button.Key),
            KeyKind.Copy or KeyKind.Paste => IsDisabled(button),
            KeyKind.AsciiToggle => _controller.Engine.Snapshot.IsAsciiMode,
            _ => false,
        };
        button.DrawLabel(dc, alternate);
        if (button.Key?.Char is 'f' or 'j')
            dc.DrawRoundedRectangle(Dim, null, new Rect(rect.X + rect.Width / 2 - 10, rect.Bottom - 11, 20, 3), 1.5, 1.5);
    }
}
