using System;
using System.Collections.Generic;
using System.Numerics;
using Rect = System.Drawing.RectangleF;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Vrime.Overlay;
using Vrime.Output;
using Vrime.Rime;

namespace Vrime.Keyboard;

public sealed class KeyboardView : IDisposable
{
    public const int Width = 1280, Height = 640;
    private const float Margin = 16, Gap = 6, Corner = 6;
    private static Color4 Solid(uint rgb, float alpha = 1) =>
        new((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

    private static readonly Color4 Background = Solid(0x1e1f24), Normal = Solid(0x33353c), Special = Solid(0x2a2c33),
        Accent = Solid(0x3b6fd8), Disabled = Solid(0x26272c), Foreground = Solid(0xe8e8ec), Dim = Solid(0x9a9ca6),
        Preedit = Solid(0x8fb4ff), Warning = Solid(0xff6b6b);

    private const int PressDurationMs = 120;
    private const float ClipboardWidth = 120, ClipboardLeft = Width - Margin - 2 * ClipboardWidth - Gap;
    private const float TextWidth = ClipboardLeft - Gap - Margin;
    private static readonly Rect PreeditClip = new(Margin, 76, TextWidth, 48);
    private readonly List<(Rect Bounds, long Until)> _presses = new(3);
    private float _caretX;

    private sealed record Button(Rect Bounds, IDWriteTextLayout Label, Action Press, KeyDef Key = null,
        IDWriteTextLayout Alternate = null, bool Highlight = false, IDWriteTextLayout Symbol = null) : IDisposable
    {
        public void Dispose()
        {
            Label.Dispose();
            Alternate?.Dispose();
            Symbol?.Dispose();
        }
    }

    private readonly List<Button> _buttons = new();
    private int _fixedCount;
    private UiLanguage _language;
    private bool _switching;
    private KeyLegends _legends;
    private readonly Vector2?[] _points = new Vector2?[3];
    private readonly Button[] _hover = new Button[3];
    private const int RepeatDelayMs = 450, RepeatIntervalMs = 75;
    private int _backspacePointer = -1;
    private long _nextRepeat;
    private readonly VrimeController _controller;
    private readonly IDWriteFactory _write = DWrite.DWriteCreateFactory<IDWriteFactory>();
    private readonly Dictionary<int, IDWriteTextFormat> _formats = new();
    private OverlayTexture _target;
    private int _adapter = -1;
    private nint _desktop;
    private bool _shift, _caps, _canSend, _dirty = true;
    private int _revision = -1;
    private IDWriteTextLayout _counter, _preedit, _status, _message;
    private string _messageText;
    private Rect _messageClip, _messageCaret;
    private float _scroll;

    internal Valve.VR.Texture_t Texture => _target.Handle;

    internal void SetAdapter(int adapter)
    {
        if (_adapter == adapter) return;
        _target?.Dispose();
        _target = null;
        _adapter = adapter;
        _dirty = true;
    }

    internal void AttachDesktop(nint hwnd)
    {
        _desktop = hwnd;
        _target?.Attach(hwnd);
        _dirty = true;
    }

    public void Dispose()
    {
        _target?.Dispose();
        _target = null;
        foreach (var button in _buttons) button.Dispose();
        _message?.Dispose();
        _counter?.Dispose();
        _preedit?.Dispose();
        _status?.Dispose();
        foreach (var format in _formats.Values) format.Dispose();
        _write.Dispose();
    }

    public event Action HideRequested;

    private IDWriteTextLayout Text(string label, int size, float width = 0)
    {
        if (!_formats.TryGetValue(size, out var format))
        {
            format = _write.CreateTextFormat("Segoe UI", size);
            _formats.Add(size, format);
        }
        var layout = _write.CreateTextLayout(label, format, width == 0 ? Width : width, 1000000);
        if (width == 0) layout.WordWrapping = WordWrapping.NoWrap;
        else layout.SetLineSpacing(LineSpacingMethod.Uniform, 50, 37);
        return layout;
    }

    public KeyboardView(VrimeController controller)
    {
        _controller = controller;
        BuildKeys();
    }

    private void BuildKeys()
    {
        _language = Ui.Language;
        _legends = LegendMap.Resolve(_controller.Current.Legends, _controller.Engine.Snapshot);
        float unit = (Width - 2 * Margin + Gap) / KeyboardLayout.RowUnits;
        float y = 192;
        foreach (var row in KeyboardLayout.Rows)
        {
            float x = Margin;
            foreach (var key in row)
            {
                var rect = new Rect(x, y, key.Width * unit - Gap, 74.4f);
                string caption = key.Kind switch
                {
                    KeyKind.Char => key.Char.ToString(),
                    KeyKind.Clear => Ui.T(key.Label, "清空", "清除"),
                    KeyKind.Send => Ui.T(key.Label, "发送", "傳送"),
                    KeyKind.Hide => Ui.T(key.Label, "隐藏", "隱藏"),
                    _ => key.Label,
                };
                char symbol = LegendMap.Symbol(_legends, key.Keysym == RimeKeys.Space ? ' ' : key.Char);
                var label = Text(caption, symbol != '\0' ? 21 : key.Kind == KeyKind.Char ? 34 : 28);
                var alternate = key.Kind switch
                {
                    KeyKind.Char => Text(key.ShiftChar.ToString(), 34),
                    KeyKind.AsciiToggle => Text("英", 28),
                    _ => null,
                };
                _buttons.Add(new Button(rect, label, () => OnKey(key), key, alternate,
                    Symbol: symbol == '\0' ? null : Text(symbol.ToString(), 36)));
                x += key.Width * unit;
            }
            y += 74.4f + Gap;
        }
        void AddClipboardButton(KeyKind kind, string label, float x)
        {
            var key = new KeyDef { Kind = kind, Label = label };
            _buttons.Add(new Button(new Rect(x, 56, ClipboardWidth, 64), Text(label, 28),
                () => OnKey(key), key));
        }
        AddClipboardButton(KeyKind.Copy, Ui.T("Copy", "复制", "複製"), ClipboardLeft);
        AddClipboardButton(KeyKind.Paste, Ui.T("Paste", "粘贴", "貼上"), ClipboardLeft + ClipboardWidth + Gap);
        _buttons.Add(new Button(new Rect(ClipboardLeft, 6, ClipboardWidth, 44), Text("Del", 24),
            () => _controller.HandleKey(RimeKeys.Delete, 0)));
        _fixedCount = _buttons.Count;
    }

    public void SetPointer(int id, Vector2? uv)
    {
        Vector2? next = uv is { } p ? new Vector2(p.X * Width, (1 - p.Y) * Height) : null;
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

    private Button Hit(Vector2? point)
    {
        if (point is { } p)
            foreach (var button in _buttons)
                if (button.Bounds.Contains(p.X, p.Y) && !IsDisabled(button)) return button;
        return null;
    }

    public bool Press(int id)
    {
        if (!_switching && _points[id] is { } point && _messageClip.Contains(point.X, point.Y) && !_controller.Engine.Snapshot.IsComposing)
        {
            var hit = _message.HitTestPoint(point.X - Margin, point.Y - Margin + _scroll, out var trailing, out _);
            _controller.PlaceCaret((int)(hit.TextPosition + (trailing ? hit.Length : 0)));
            return true;
        }
        if (_switching != _controller.Engine.Snapshot.InSwitcher) return false;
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
            case KeyKind.Keysym when key.Keysym == RimeKeys.F1 + 3:
                _shift = false;
                _controller.OpenSwitcher();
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
        if (_messageText != _controller.Message)
        {
            _message?.Dispose();
            _messageText = _controller.Message;
            _message = Text(_messageText, 34, TextWidth - 2);
        }
        _message.HitTestTextPosition((uint)_controller.Caret, false, out var caret);
        float height = composing ? 50 : 100;
        _scroll = Math.Clamp(_scroll, Math.Max(0, caret.Y + 50 - height), Math.Max(0, caret.Y));
        _scroll = Math.Min(_scroll, Math.Max(0, _message.Metrics.Height - height));
        _messageClip = new Rect(Margin, Margin, TextWidth, height);
        _messageCaret = new Rect(Margin + caret.X, Margin + caret.Y - _scroll + 6, 2, 38);
    }

    private void RefreshContent()
    {
        var engine = _controller.Engine;
        var snap = engine.Snapshot;
        if (_switching != snap.InSwitcher || _language != Ui.Language ||
            (!_switching && _legends != LegendMap.Resolve(_controller.Current.Legends, snap)))
        {
            foreach (var button in _buttons) button.Dispose();
            _buttons.Clear();
            _switching = snap.InSwitcher;
            _fixedCount = 0;
            _presses.Clear();
            _backspacePointer = -1;
            if (!_switching) BuildKeys();
        }
        for (int i = _fixedCount; i < _buttons.Count; i++) _buttons[i].Dispose();
        _buttons.RemoveRange(_fixedCount, _buttons.Count - _fixedCount);
        if (_switching)
        {
            BuildSwitcher(snap);
            for (int i = 0; i < _points.Length; i++) _hover[i] = Hit(_points[i]);
            return;
        }
        LayoutMessage(snap.Preedit.Length != 0);
        int length = _controller.MessageLength;
        _counter?.Dispose();
        _status?.Dispose();
        _preedit?.Dispose();
        _counter = Text($"{length}/{OscChatbox.MaxLength}", 24);
        _status = Text(engine.State == RimeEngineState.Ready ? $"{snap.SchemaName}   {_controller.OutputStatus}"
            : $"Rime: {EngineStatus(engine.State)}   {engine.Error ?? engine.LastNotification}", 20);
        _preedit = Text(snap.Preedit, 30);
        _preedit.HitTestTextPosition((uint)snap.CaretIndex, false, out var caret);
        _caretX = caret.X;
        float x = Margin;
        for (int i = 0; i < Math.Min(10, snap.Candidates.Count); i++)
        {
            int index = i;
            var c = snap.Candidates[i];
            var label = Text(string.IsNullOrEmpty(c.Comment) ? $"{c.Label}. {c.Text}" : $"{c.Label}. {c.Text} {c.Comment}", 30);
            float width = label.Metrics.Width + 24;
            if (x + width > 1140) { label.Dispose(); continue; }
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

    private void BuildSwitcher(RimeSnapshot snap)
    {
        _language = Ui.Language;
        _status?.Dispose();
        _status = Text(Ui.T("Rime · Schemas and options", "Rime · 方案与选项", "Rime · 方案與選項"), 32);
        _buttons.Add(new Button(new Rect(1064, 14, 200, 68), Text(Ui.T("Cancel", "取消", "取消"), 28),
            () => _controller.HandleKey(RimeKeys.Escape, 0)));

        // Keep Rime's page-relative indices, including when the user sets a large page size.
        int count = snap.Candidates.Count;
        int columns = count <= 6 ? 1 : 2;
        int rows = Math.Max(1, (count + columns - 1) / columns);
        float height = 446f / rows, width = (Width - 2 * Margin + Gap) / columns;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var c = snap.Candidates[i];
            string caption = $"{c.Label}.  {c.Text}";
            if (!string.IsNullOrEmpty(c.Comment)) caption += "   " + c.Comment;
            var bounds = new Rect(Margin + i / rows * width, 96 + i % rows * height, width - Gap, height - Gap);
            var label = Text(caption, 30);
            if (label.Metrics.Width > bounds.Width - 32)
            {
                int size = Math.Max(18, (int)(30 * (bounds.Width - 32) / label.Metrics.Width));
                label.Dispose();
                label = Text(caption, size);
            }
            _buttons.Add(new Button(bounds, label, () => _controller.SelectCandidate(index), Highlight: index == snap.HighlightedIndex));
        }
        if (snap.PageNo > 0)
            _buttons.Add(new Button(new Rect(16, 550, 610, 74), Text(Ui.T("◀  Previous", "◀  上一页", "◀  上一頁"), 28),
                () => _controller.HandleKey(RimeKeys.PageUp, 0)));
        if (!snap.IsLastPage)
            _buttons.Add(new Button(new Rect(654, 550, 610, 74), Text(Ui.T("Next  ▶", "下一页  ▶", "下一頁  ▶"), 28),
                () => _controller.HandleKey(RimeKeys.PageDown, 0)));
    }

    private static string EngineStatus(RimeEngineState state) => state switch
    {
        RimeEngineState.Starting => Ui.T("Starting", "正在启动", "正在啟動"),
        RimeEngineState.Deploying => Ui.T("Deploying", "正在部署", "正在部署"),
        RimeEngineState.Failed => Ui.T("Failed", "启动失败", "啟動失敗"),
        _ => Ui.T("Stopped", "已停止", "已停止"),
    };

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
        if (_target == null)
        {
            _target = new OverlayTexture(_adapter);
            if (_desktop != 0) _target.Attach(_desktop);
        }
        var dc = _target;
        dc.Begin(Background);
        if (_switching) dc.Text(_status, Margin, 24, Preedit);
        else DrawEditor(dc);
        foreach (var button in _buttons) DrawButton(dc, button);
        foreach (var press in _presses)
        {
            dc.Fill(press.Bounds, Solid(0x8fb4ff, 0.35f), Corner);
            var underline = new Rect(press.Bounds.Left + Corner, press.Bounds.Bottom - 4, press.Bounds.Width - 2 * Corner, 4);
            dc.Fill(underline, Preedit, 2);
        }
        dc.End();
        return true;
    }

    private void DrawEditor(OverlayTexture dc)
    {
        dc.Clip(_messageClip);
        dc.Text(_message, Margin, Margin - _scroll, Foreground);
        dc.PopClip();
        if (!_controller.Engine.Snapshot.IsComposing) dc.Fill(_messageCaret, Preedit);
        dc.Text(_counter, Width - Margin - _counter.Metrics.Width, Margin,
            _controller.MessageLength > OscChatbox.MaxLength ? Warning : Dim);
        if (_controller.Engine.Snapshot.Preedit.Length > 0)
        {
            float left = Math.Min(Margin, Margin + TextWidth - 2 - _caretX);
            dc.Clip(PreeditClip);
            dc.Text(_preedit, left, 100 - _preedit.Metrics.Height / 2, Preedit);
            dc.Fill(new Rect(left + _caretX, 84, 2, 32), Preedit);
            dc.PopClip();
        }
        dc.Text(_status, Margin, 609 - _status.Metrics.Height / 2, Dim);
    }

    private void DrawButton(OverlayTexture dc, Button button)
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
        dc.Fill(rect, brush, Corner);
        foreach (var hit in _hover)
        {
            if (!ReferenceEquals(hit, button)) continue;
            dc.Fill(rect, Solid(0xffffff, 0.18f), Corner);
            break;
        }
        bool alternate = kind switch
        {
            KeyKind.Char => UseAlternate(button.Key),
            KeyKind.AsciiToggle => _controller.Engine.Snapshot.IsAsciiMode,
            _ => false,
        };
        var label = alternate ? button.Alternate : button.Label;
        if (!alternate && button.Symbol is { } symbol)
        {
            dc.Text(label, rect.Left + 7, rect.Top + 1, Preedit);
            dc.Text(symbol, rect.X + (rect.Width - symbol.Metrics.Width) / 2,
                rect.Y + (rect.Height - symbol.Metrics.Height) / 2 + 6, Foreground);
            return;
        }
        var metrics = label.Metrics;
        if (_switching) dc.Clip(rect);
        dc.Text(label, rect.X + (rect.Width - metrics.Width) / 2, rect.Y + (rect.Height - metrics.Height) / 2,
            IsDisabled(button) ? Dim : Foreground);
        if (_switching) dc.PopClip();
        if (button.Key?.Char is 'f' or 'j')
            dc.Fill(new Rect(rect.X + rect.Width / 2 - 10, rect.Bottom - 11, 20, 3), Dim, 1.5f);
    }
}
