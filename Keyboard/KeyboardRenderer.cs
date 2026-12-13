using System;
using System.Collections.Generic;
using Rect = System.Drawing.RectangleF;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Vrime.Overlay;
using static Vrime.Keyboard.KeyboardGeometry;

namespace Vrime.Keyboard;

/// <summary>A laid-out piece of text with its measured size.</summary>
internal sealed class TextLabel : IDisposable
{
    internal readonly IDWriteTextLayout Layout;
    internal readonly float Width, Height;

    internal TextLabel(IDWriteTextLayout layout)
    {
        Layout = layout;
        var metrics = layout.Metrics;
        Width = metrics.Width;
        Height = metrics.Height;
    }

    public void Dispose() => Layout.Dispose();
}

/// <summary>
/// Draws the keyboard into the single shared target. It only turns content and interaction state into pixels;
/// it never invokes application actions.
/// </summary>
internal sealed class KeyboardRenderer : IDisposable
{
    private static Color4 Solid(uint rgb, float alpha = 1) =>
        new((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

    private static readonly Color4 Background = Solid(0x1e1f24), Normal = Solid(0x33353c), Special = Solid(0x2a2c33),
        Accent = Solid(0x3b6fd8), Disabled = Solid(0x26272c), Foreground = Solid(0xe8e8ec), Dim = Solid(0x9a9ca6),
        Preedit = Solid(0x8fb4ff), Warning = Solid(0xff6b6b), HoverOverlay = Solid(0xffffff, 0.18f),
        PressOverlay = Solid(0x8fb4ff, 0.35f);

    private sealed class Button : IDisposable
    {
        internal readonly KeyboardTarget Target;
        internal readonly TextLabel Label, Alternate, Symbol;
        internal readonly bool Highlight;

        internal Button(KeyboardTarget target, TextLabel label, TextLabel alternate, TextLabel symbol, bool highlight)
        {
            Target = target;
            Label = label;
            Alternate = alternate;
            Symbol = symbol;
            Highlight = highlight;
        }

        public void Dispose()
        {
            Label.Dispose();
            Alternate?.Dispose();
            Symbol?.Dispose();
        }
    }

    private readonly IDWriteFactory _write = DWrite.DWriteCreateFactory<IDWriteFactory>();
    private readonly Dictionary<int, IDWriteTextFormat> _formats = new();
    private readonly List<Button> _keys = new(), _items = new();
    private OverlayTexture _target;
    private int _adapter = -1;
    private nint _desktop;
    private bool _switcher, _ascii, _composing, _overLimit;
    private TextLabel _message, _counter, _preedit, _status;
    private string _messageText, _statusText, _preeditText;
    private int _messageCaret = -1, _counterLength = -1, _statusSize, _preeditCaret = -1;
    private Rect _messageClip, _messageCaretRect;
    private float _scroll, _preeditCaretX;

    /// <summary>True until the next <see cref="Draw"/>; set by every content or target change.</summary>
    internal bool Invalid { get; private set; } = true;

    internal void Invalidate() => Invalid = true;

    internal Valve.VR.Texture_t Texture => Target().Handle;

    internal string MessageText => _messageText;

    internal void SetAdapter(int adapter)
    {
        if (_adapter == adapter) return;
        _target?.Dispose();
        _target = null;
        _adapter = adapter;
        Invalid = true;
    }

    internal void AttachDesktop(nint hwnd)
    {
        _desktop = hwnd;
        _target?.Attach(hwnd);
        Invalid = true;
    }

    private OverlayTexture Target()
    {
        if (_target != null) return _target;
        _target = new OverlayTexture(_adapter, Width, Height);
        if (_desktop != 0) _target.Attach(_desktop);
        return _target;
    }

    private IDWriteTextFormat Format(int size)
    {
        if (!_formats.TryGetValue(size, out var format))
        {
            format = _write.CreateTextFormat("Segoe UI", size);
            _formats.Add(size, format);
        }
        return format;
    }

    internal TextLabel Label(string text, int size)
    {
        var layout = _write.CreateTextLayout(text, Format(size), Width, 1000000);
        layout.WordWrapping = WordWrapping.NoWrap;
        return new TextLabel(layout);
    }

    private TextLabel Paragraph(string text, int size, float width)
    {
        var layout = _write.CreateTextLayout(text, Format(size), width, 1000000);
        layout.SetLineSpacing(LineSpacingMethod.Uniform, 50, 37);
        return new TextLabel(layout);
    }

    internal void ClearKeys()
    {
        foreach (var button in _keys) button.Dispose();
        _keys.Clear();
        Invalid = true;
    }

    internal void ClearItems()
    {
        foreach (var button in _items) button.Dispose();
        _items.Clear();
        Invalid = true;
    }

    /// <summary>Adds a key; the renderer takes ownership of the labels.</summary>
    internal void AddKey(KeyboardTarget target, TextLabel label, TextLabel alternate = null, TextLabel symbol = null)
    {
        _keys.Add(new Button(target, label, alternate, symbol, false));
        Invalid = true;
    }

    /// <summary>Adds a candidate or switcher button; the renderer takes ownership of the label.</summary>
    internal void AddItem(KeyboardTarget target, TextLabel label, bool highlight = false)
    {
        _items.Add(new Button(target, label, null, null, highlight));
        Invalid = true;
    }

    internal void SetMode(bool switcher, bool ascii)
    {
        if (_switcher == switcher && _ascii == ascii) return;
        _switcher = switcher;
        _ascii = ascii;
        Invalid = true;
    }

    internal void SetMessage(string text, int caret, bool composing)
    {
        bool textChanged = _message == null || _messageText != text;
        if (!textChanged && caret == _messageCaret && composing == _composing) return;
        if (textChanged)
        {
            _message?.Dispose();
            _messageText = text;
            _message = Paragraph(text, 34, TextWidth - 2);
        }
        _messageCaret = caret;
        _composing = composing;
        _message.Layout.HitTestTextPosition((uint)caret, false, out var position);
        float height = composing ? 50 : 100;
        _scroll = Math.Clamp(_scroll, Math.Max(0, position.Y + 50 - height), Math.Max(0, position.Y));
        _scroll = Math.Min(_scroll, Math.Max(0, _message.Height - height));
        _messageClip = composing ? ComposingMessageBounds : MessageBounds;
        _messageCaretRect = new Rect(Margin + position.X, Margin + position.Y - _scroll + 6, 2, 38);
        Invalid = true;
    }

    /// <summary>Text index under a surface point of the message area, or -1 before any message was laid out.</summary>
    internal int MessageIndexAt(float x, float y)
    {
        if (_message == null) return -1;
        var hit = _message.Layout.HitTestPoint(x - Margin, y - Margin + _scroll, out var trailing, out _);
        return (int)(hit.TextPosition + (trailing ? hit.Length : 0));
    }

    internal void SetCounter(int length, int max)
    {
        if (_counter != null && length == _counterLength) return;
        _counter?.Dispose();
        _counterLength = length;
        _overLimit = length > max;
        _counter = Label($"{length}/{max}", 24);
        Invalid = true;
    }

    internal void SetStatus(string text, int size)
    {
        if (_status != null && _statusSize == size && _statusText == text) return;
        _status?.Dispose();
        _statusText = text;
        _statusSize = size;
        _status = Label(text, size);
        Invalid = true;
    }

    internal void SetPreedit(string text, int caret)
    {
        if (_preedit != null && _preeditCaret == caret && _preeditText == text) return;
        _preedit?.Dispose();
        _preeditText = text;
        _preeditCaret = caret;
        _preedit = Label(text, 30);
        _preedit.Layout.HitTestTextPosition((uint)caret, false, out var position);
        _preeditCaretX = position.X;
        Invalid = true;
    }

    internal void Draw(KeyboardInteraction ui)
    {
        Invalid = false;
        var dc = Target();
        dc.Begin(Background);
        if (_switcher) dc.Text(_status.Layout, Margin, 24, Preedit);
        else DrawEditor(dc);
        foreach (var button in _keys) DrawButton(dc, ui, button);
        foreach (var button in _items) DrawButton(dc, ui, button);
        for (int i = 0; i < ui.PressCount; i++)
        {
            var bounds = ui.PressBounds(i);
            dc.Fill(bounds, PressOverlay, Corner);
            dc.Fill(new Rect(bounds.Left + Corner, bounds.Bottom - 4, bounds.Width - 2 * Corner, 4), Preedit, 2);
        }
        dc.End();
    }

    private void DrawEditor(OverlayTexture dc)
    {
        dc.Clip(_messageClip);
        dc.Text(_message.Layout, Margin, Margin - _scroll, Foreground);
        dc.PopClip();
        if (!_composing) dc.Fill(_messageCaretRect, Preedit);
        dc.Text(_counter.Layout, Width - Margin - _counter.Width, Margin, _overLimit ? Warning : Dim);
        if (_preeditText.Length > 0)
        {
            float left = Math.Min(Margin, Margin + TextWidth - 2 - _preeditCaretX);
            dc.Clip(PreeditClip);
            dc.Text(_preedit.Layout, left, 100 - _preedit.Height / 2, Preedit);
            dc.Fill(new Rect(left + _preeditCaretX, 84, 2, 32), Preedit);
            dc.PopClip();
        }
        dc.Text(_status.Layout, Margin, 609 - _status.Height / 2, Dim);
    }

    private void DrawButton(OverlayTexture dc, KeyboardInteraction ui, Button button)
    {
        var target = button.Target;
        var rect = target.Bounds;
        var kind = target.Key?.Kind;
        bool enabled = ui.IsEnabled(target);
        var brush = kind switch
        {
            KeyKind.Char => Normal,
            KeyKind.Copy or KeyKind.Paste or KeyKind.Send when !enabled => Disabled,
            KeyKind.Send => Accent,
            KeyKind.Shift when ui.Shift => Accent,
            KeyKind.CapsLock when ui.Caps => Accent,
            _ => button.Highlight ? Accent : Special,
        };
        dc.Fill(rect, brush, Corner);
        if (ui.IsHovered(target)) dc.Fill(rect, HoverOverlay, Corner);
        bool alternate = kind switch
        {
            KeyKind.Char => ui.UseAlternate(target.Key),
            KeyKind.AsciiToggle => _ascii,
            _ => false,
        };
        var label = alternate ? button.Alternate : button.Label;
        if (!alternate && button.Symbol is { } symbol)
        {
            dc.Text(label.Layout, rect.Left + 7, rect.Top + 1, Preedit);
            dc.Text(symbol.Layout, rect.X + (rect.Width - symbol.Width) / 2,
                rect.Y + (rect.Height - symbol.Height) / 2 + 6, Foreground);
            return;
        }
        if (_switcher) dc.Clip(rect);
        dc.Text(label.Layout, rect.X + (rect.Width - label.Width) / 2, rect.Y + (rect.Height - label.Height) / 2,
            enabled ? Foreground : Dim);
        if (_switcher) dc.PopClip();
        if (target.Key?.Char is 'f' or 'j')
            dc.Fill(new Rect(rect.X + rect.Width / 2 - 10, rect.Bottom - 11, 20, 3), Dim, 1.5f);
    }

    public void Dispose()
    {
        _target?.Dispose();
        _target = null;
        foreach (var button in _keys) button.Dispose();
        foreach (var button in _items) button.Dispose();
        _keys.Clear();
        _items.Clear();
        _message?.Dispose();
        _counter?.Dispose();
        _preedit?.Dispose();
        _status?.Dispose();
        foreach (var format in _formats.Values) format.Dispose();
        _formats.Clear();
        _write.Dispose();
    }
}
