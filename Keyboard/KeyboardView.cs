using System;
using System.Collections.Generic;
using System.Numerics;
using Vrime.Output;
using Vrime.Rime;
using static Vrime.Keyboard.KeyboardGeometry;

namespace Vrime.Keyboard;

/// <summary>
/// The keyboard shown in VR and on the desktop: wires a <see cref="ChatSession"/> to pointer interaction and a
/// single render target, rebuilding only the parts whose inputs changed.
/// </summary>
internal sealed class KeyboardView : IDisposable
{
    private readonly ChatSession _session;
    private readonly KeyboardInteraction _ui;
    private readonly KeyboardRenderer _renderer = new();
    private readonly List<KeyboardTarget> _targets = new();
    private readonly List<KeyboardTarget> _dynamic = new();
    private bool _built, _switching;
    private UiLanguage _language;
    private KeyLegends _legends;
    private int _revision, _version;
    private string _statusLine;
    private (RimeEngineState State, string Schema, string Output, string Note, UiLanguage Language) _status;

    internal Valve.VR.Texture_t Texture => _renderer.Texture;

    public event Action HideRequested
    {
        add => _ui.HideRequested += value;
        remove => _ui.HideRequested -= value;
    }

    internal KeyboardView(ChatSession session, Action playKeySound)
    {
        _session = session;
        _ui = new KeyboardInteraction(session);
        _ui.KeyActivated += playKeySound;
        _ui.MessageHitTest = MessageIndexAt;
    }

    internal void SetAdapter(int adapter) => _renderer.SetAdapter(adapter);

    internal void AttachDesktop(nint hwnd) => _renderer.AttachDesktop(hwnd);

    public void SetPointer(int id, Vector2? uv) => _ui.SetPointer(id, uv);

    public bool Press(int id) => _ui.Press(id);

    internal void Release(int id) => _ui.Release(id);

    internal int? RepeatBackspace() => _ui.RepeatBackspace();

    public void Dispose() => _renderer.Dispose();

    /// <returns>True if the surface was redrawn and should be presented.</returns>
    public bool Render()
    {
        var snap = _session.Snapshot;
        if (!_built || _revision != _session.Revision || _version != snap.Version || _language != Ui.Language)
            Refresh(snap);
        if (_ui.Update()) _renderer.Invalidate();
        if (!_renderer.Invalid) return false;
        _renderer.Draw(_ui);
        return true;
    }

    // Only what the newer revision actually changed is rebuilt: keys on mode, language or legend changes,
    // candidates on a new snapshot, and the text labels when their own inputs differ.
    private void Refresh(RimeSnapshot snap)
    {
        bool switching = snap.InSwitcher;
        var language = Ui.Language;
        var legends = switching ? _legends : LegendMap.Resolve(_session.Legends, snap);
        bool keysChanged = !_built || switching != _switching || language != _language || legends != _legends;
        bool itemsChanged = keysChanged || _version != snap.Version;
        _built = true;
        _switching = switching;
        _language = language;
        _legends = legends;
        _version = snap.Version;
        _revision = _session.Revision;

        _renderer.SetMode(switching, snap.IsAsciiMode);
        if (keysChanged)
        {
            _renderer.ClearKeys();
            if (!switching) BuildKeys();
        }
        if (itemsChanged)
        {
            _renderer.ClearItems();
            _dynamic.Clear();
            if (switching) BuildSwitcher(snap);
            else BuildCandidates(snap);
        }
        if (switching)
            _renderer.SetStatus(Ui.T("Rime · Schemas and options", "Rime · 方案与选项", "Rime · 方案與選項"), 32);
        else
        {
            _renderer.SetMessage(_session.Message, _session.Caret, snap.IsComposing);
            _renderer.SetCounter(_session.MessageLength, ChatboxService.MaxLength);
            _renderer.SetStatus(StatusLine(snap), 20);
            _renderer.SetPreedit(snap.Preedit, snap.CaretIndex);
        }
        if (itemsChanged) PublishTargets();
    }

    private void PublishTargets()
    {
        _targets.Clear();
        if (!_switching)
        {
            _targets.Add(MessageTarget);
            for (int i = 0; i < FixedTargets.Count; i++) _targets.Add(FixedTargets[i]);
        }
        _targets.AddRange(_dynamic);
        _ui.SetTargets(_targets, _switching);
    }

    private int MessageIndexAt(float x, float y) =>
        _renderer.MessageText == _session.Message ? _renderer.MessageIndexAt(x, y) : -1;

    private string StatusLine(RimeSnapshot snap)
    {
        var state = _session.EngineState;
        string schema = snap.SchemaName, output = _session.OutputStatus, note = _session.EngineStatusText;
        var status = (state, schema, output, note, _language);
        if (_statusLine == null || _status != status)
        {
            _status = status;
            _statusLine = state == RimeEngineState.Ready ? $"{schema}   {output}" : $"Rime: {EngineStatus(state)}   {note}";
        }
        return _statusLine;
    }

    private static string EngineStatus(RimeEngineState state) => state switch
    {
        RimeEngineState.Starting => Ui.T("Starting", "正在启动", "正在啟動"),
        RimeEngineState.Deploying => Ui.T("Deploying", "正在部署", "正在部署"),
        RimeEngineState.Failed => Ui.T("Failed", "启动失败", "啟動失敗"),
        _ => Ui.T("Stopped", "已停止", "已停止"),
    };

    private void BuildKeys()
    {
        foreach (var target in FixedTargets)
        {
            var key = target.Key;
            string caption = key.Kind switch
            {
                KeyKind.Char => key.Char.ToString(),
                KeyKind.Clear => Ui.T(key.Label, "清空", "清除"),
                KeyKind.Send => Ui.T(key.Label, "发送", "傳送"),
                KeyKind.Hide => Ui.T(key.Label, "隐藏", "隱藏"),
                KeyKind.Copy => Ui.T(key.Label, "复制", "複製"),
                KeyKind.Paste => Ui.T(key.Label, "粘贴", "貼上"),
                _ => key.Label,
            };
            char symbol = LegendMap.Symbol(_legends, key.Keysym == RimeKeys.Space ? ' ' : key.Char);
            int size = symbol != '\0' ? 21 : key.Kind == KeyKind.Char ? 34 : key == KeyboardLayout.DeleteKey ? 24 : 28;
            var alternate = key.Kind switch
            {
                KeyKind.Char => _renderer.Label(key.ShiftChar.ToString(), 34),
                KeyKind.AsciiToggle => _renderer.Label("英", 28),
                _ => null,
            };
            _renderer.AddKey(target, _renderer.Label(caption, size), alternate,
                symbol == '\0' ? null : _renderer.Label(symbol.ToString(), 36));
        }
    }

    private void BuildCandidates(RimeSnapshot snap)
    {
        float x = Margin;
        int count = Math.Min(10, snap.Candidates.Count);
        for (int i = 0; i < count; i++)
        {
            var c = snap.Candidates[i];
            var label = _renderer.Label(string.IsNullOrEmpty(c.Comment) ? $"{c.Label}. {c.Text}" : $"{c.Label}. {c.Text} {c.Comment}", 30);
            if (!TryPlaceCandidate(ref x, label.Width, out var bounds))
            {
                label.Dispose();
                continue;
            }
            AddItem(new KeyboardTarget(bounds, TargetKind.Candidate, index: i, snapshotVersion: snap.Version), label,
                i == snap.HighlightedIndex);
        }
        if (snap.Candidates.Count == 0) return;
        AddItem(new KeyboardTarget(PageUpBounds, TargetKind.PageUp, snapshotVersion: snap.Version), _renderer.Label("◀", 26));
        AddItem(new KeyboardTarget(PageDownBounds, TargetKind.PageDown, snapshotVersion: snap.Version), _renderer.Label("▶", 26));
    }

    private void BuildSwitcher(RimeSnapshot snap)
    {
        AddItem(new KeyboardTarget(SwitcherCancelBounds, TargetKind.Cancel, snapshotVersion: snap.Version),
            _renderer.Label(Ui.T("Cancel", "取消", "取消"), 28));

        // Keep Rime's page-relative indices, including when the user sets a large page size.
        int count = snap.Candidates.Count;
        for (int i = 0; i < count; i++)
        {
            var c = snap.Candidates[i];
            string caption = $"{c.Label}.  {c.Text}";
            if (!string.IsNullOrEmpty(c.Comment)) caption += "   " + c.Comment;
            var bounds = SwitcherCell(i, count);
            var label = _renderer.Label(caption, 30);
            if (label.Width > bounds.Width - 32)
            {
                int size = Math.Max(18, (int)(30 * (bounds.Width - 32) / label.Width));
                label.Dispose();
                label = _renderer.Label(caption, size);
            }
            AddItem(new KeyboardTarget(bounds, TargetKind.Candidate, index: i, snapshotVersion: snap.Version), label,
                i == snap.HighlightedIndex);
        }
        if (snap.PageNo > 0)
            AddItem(new KeyboardTarget(SwitcherPreviousBounds, TargetKind.PageUp, snapshotVersion: snap.Version),
                _renderer.Label(Ui.T("◀  Previous", "◀  上一页", "◀  上一頁"), 28));
        if (!snap.IsLastPage)
            AddItem(new KeyboardTarget(SwitcherNextBounds, TargetKind.PageDown, snapshotVersion: snap.Version),
                _renderer.Label(Ui.T("Next  ▶", "下一页  ▶", "下一頁  ▶"), 28));
    }

    private void AddItem(KeyboardTarget target, TextLabel label, bool highlight = false)
    {
        _dynamic.Add(target);
        _renderer.AddItem(target, label, highlight);
    }
}
