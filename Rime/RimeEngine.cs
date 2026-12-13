using System;
using System.IO;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Vrime.Rime
{
    public enum RimeEngineState { Stopped, Starting, Deploying, Ready, Failed }
    internal enum RimeFailure { None, Deployment, Session }

    public readonly struct RimeCandidateItem
    {
        public readonly string Label;
        public readonly string Text;
        public readonly string Comment;

        public RimeCandidateItem(string label, string text, string comment)
        {
            Label = label;
            Text = text;
            Comment = comment;
        }
    }

    /// <summary>Read-only view of the latest session state, reused between keys.</summary>
    public sealed class RimeSnapshot
    {
        private readonly List<RimeCandidateItem> _candidates = new();
        internal RimeSnapshot() => Candidates = _candidates.AsReadOnly();
        internal int Version { get; private set; }
        internal string SchemaId { get; set; } = "";
        internal bool InSwitcher => SchemaId == ".default";
        public string SchemaName { get; internal set; } = "";
        public bool IsAsciiMode { get; internal set; }
        public bool IsComposing { get; internal set; }
        public string Preedit { get; internal set; } = "";
        public int CaretIndex { get; internal set; }
        public IReadOnlyList<RimeCandidateItem> Candidates { get; }
        public int HighlightedIndex { get; internal set; }
        public int PageNo { get; internal set; }
        public bool IsLastPage { get; internal set; }

        internal List<RimeCandidateItem> BeginRefresh()
        {
            Version++;
            _candidates.Clear();
            Preedit = "";
            CaretIndex = HighlightedIndex = PageNo = 0;
            IsLastPage = true;
            return _candidates;
        }
    }

    /// <summary>
    /// One librime instance with a single session. All members except the constructor
    /// must be called from the same (main) thread; startup work runs on a worker task.
    /// </summary>
    public sealed class RimeEngine : IDisposable
    {
        // RimeSetup initializes glog, which aborts the process if initialized twice.
        private static bool _setupDone;

        private static readonly ConcurrentQueue<KeyValuePair<string, string>> PendingNotifications =
            new ConcurrentQueue<KeyValuePair<string, string>>();

        // Static so the delegate outlives every native call that may invoke it.
        private static readonly RimeNative.NotificationHandler NotificationHandler = OnNotification;

        public RimeEngineState State { get; private set; } = RimeEngineState.Stopped;
        public string Error { get; private set; }
        internal RimeFailure Failure { get; private set; }
        public string LastNotification { get; private set; }
        public RimeSnapshot Snapshot { get; } = new RimeSnapshot();

        private Task _startTask;
        private bool _initialized;
        private UIntPtr _session;

        /// <summary>Mirrors the Weasel config, loads librime and starts deployment in the background.</summary>
        public void Start(string userDataDir, string logDir, string version)
        {
            if (State != RimeEngineState.Stopped)
                throw new InvalidOperationException($"RimeEngine already started (state {State}).");

            State = RimeEngineState.Starting;
            _startTask = Task.Run(() =>
            {
                Directory.CreateDirectory(logDir);
                var weasel = WeaselInstall.Find();
                RimeConfigMirror.Sync(weasel.UserDataDir, userDataDir);
                weasel.LoadRimeDll();

                // librime and glog keep pointers into the traits strings, so they are
                // allocated once per Start and intentionally never freed.
                var traits = new RimeNative.RimeTraits
                {
                    data_size = RimeNative.DataSize<RimeNative.RimeTraits>(),
                    shared_data_dir = Utf8(weasel.SharedDataDir),
                    user_data_dir = Utf8(userDataDir),
                    distribution_name = Utf8("vrime"),
                    distribution_code_name = Utf8("vrime"),
                    distribution_version = Utf8(version),
                    app_name = Utf8("rime.vrime"),
                    min_log_level = 1,
                    log_dir = Utf8(logDir),
                };

                if (!_setupDone)
                {
                    RimeNative.RimeSetup(ref traits);
                    _setupDone = true;
                }
                RimeNative.RimeSetNotificationHandler(NotificationHandler, IntPtr.Zero);
                RimeNative.RimeInitialize(ref traits);
                _initialized = true;
                // Returns False when nothing changed; otherwise deploys on librime's maintenance thread.
                RimeNative.RimeStartMaintenance(RimeNative.False);
            });
        }

        /// <summary>Advances startup; call once per frame.</summary>
        public void Tick()
        {
            while (PendingNotifications.TryDequeue(out var n))
            {
                LastNotification = $"{n.Key}: {n.Value}";
                if (n is {Key: "deploy", Value: "failure"})
                    Failure = RimeFailure.Deployment;
            }

            if (State == RimeEngineState.Starting && _startTask.IsCompleted)
            {
                if (_startTask.IsFaulted)
                {
                    State = RimeEngineState.Failed;
                    Error = _startTask.Exception?.GetBaseException().Message;
                    return;
                }
                State = RimeEngineState.Deploying;
            }

            if (State == RimeEngineState.Deploying && RimeNative.RimeIsMaintenancing() == RimeNative.False)
            {
                _session = RimeNative.RimeCreateSession();
                if (_session == UIntPtr.Zero)
                {
                    State = RimeEngineState.Failed;
                    Failure = RimeFailure.Session;
                    return;
                }
                State = RimeEngineState.Ready;
                Refresh();
            }
        }

        /// <returns>True if Rime consumed the key; otherwise the caller should apply it itself.</returns>
        public bool ProcessKey(int keysym, int mask, out string commit)
        {
            commit = null;
            if (State != RimeEngineState.Ready) return false;
            var handled = RimeNative.RimeProcessKey(_session, keysym, mask) != RimeNative.False;
            commit = TakeCommit();
            Refresh();
            return handled;
        }

        /// <param name="index">Zero-based index on the current page.</param>
        public bool SelectCandidate(int index, out string commit)
        {
            commit = null;
            if (State != RimeEngineState.Ready) return false;
            var ok = RimeNative.RimeSelectCandidateOnCurrentPage(_session, (UIntPtr)index) != RimeNative.False;
            commit = TakeCommit();
            Refresh();
            return ok;
        }

        public void ClearComposition()
        {
            if (State != RimeEngineState.Ready) return;
            RimeNative.RimeClearComposition(_session);
            Refresh();
        }

        /// <summary>Sets a runtime switch such as "ascii_mode" or "full_shape".</summary>
        public void SetOption(string option, bool value)
        {
            if (State != RimeEngineState.Ready) return;
            RimeNative.RimeSetOption(_session, option, value ? RimeNative.True : RimeNative.False);
            Refresh();
        }

        public void Dispose()
        {
            // Startup touches librime on the worker; it must finish before teardown.
            if (_startTask != null && !_startTask.IsCompleted)
            {
                try { _startTask.Wait(); }
                catch (AggregateException) { /* already reported via State/Error */ }
            }

            if (_initialized)
            {
                if (_session != UIntPtr.Zero)
                {
                    RimeNative.RimeDestroySession(_session);
                    _session = UIntPtr.Zero;
                }
                if (RimeNative.RimeIsMaintenancing() != RimeNative.False)
                    RimeNative.RimeJoinMaintenanceThread();
                // The handler delegate dies with this domain; librime must not call it afterward.
                RimeNative.RimeSetNotificationHandler(null, IntPtr.Zero);
                RimeNative.RimeFinalize();
                _initialized = false;
            }
            State = RimeEngineState.Stopped;
        }

        internal bool OpenSwitcher(out string commit)
        {
            commit = null;
            if (State != RimeEngineState.Ready || RimeNative.RimeConfigOpen("default", out var config) == 0)
                return false;
            try
            {
                // Only send a configured shortcut: a remapped F4 may commit text instead.
                for (int i = 0; ; i++)
                {
                    var key = RimeNative.FromUtf8(RimeNative.RimeConfigGetCString(ref config, $"switcher/hotkeys/@{i}"));
                    if (key == null) return false;
                    int mask = key switch
                    {
                        "F4" => 0,
                        "Control+grave" => RimeKeys.ControlMask,
                        "Control+Shift+grave" => RimeKeys.ControlMask | RimeKeys.ShiftMask,
                        _ => -1,
                    };
                    if (mask < 0) continue;
                    ProcessKey(mask == 0 ? RimeKeys.F1 + 3 : '`', mask, out commit);
                    return Snapshot.InSwitcher;
                }
            }
            finally { RimeNative.RimeConfigClose(ref config); }
        }

        private string TakeCommit()
        {
            var commit = new RimeNative.RimeCommit { data_size = RimeNative.DataSize<RimeNative.RimeCommit>() };
            if (RimeNative.RimeGetCommit(_session, ref commit) == RimeNative.False) return null;
            var text = RimeNative.FromUtf8(commit.text);
            RimeNative.RimeFreeCommit(ref commit);
            return text;
        }

        private void Refresh()
        {
            var s = Snapshot;

            var status = new RimeNative.RimeStatus { data_size = RimeNative.DataSize<RimeNative.RimeStatus>() };
            if (RimeNative.RimeGetStatus(_session, ref status) != RimeNative.False)
            {
                s.SchemaId = RimeNative.FromUtf8(status.schema_id) ?? "";
                s.SchemaName = RimeNative.FromUtf8(status.schema_name) ?? "";
                s.IsAsciiMode = status.is_ascii_mode != RimeNative.False;
                s.IsComposing = status.is_composing != RimeNative.False;
                RimeNative.RimeFreeStatus(ref status);
            }

            var candidates = s.BeginRefresh();

            var ctx = new RimeNative.RimeContext { data_size = RimeNative.DataSize<RimeNative.RimeContext>() };
            if (RimeNative.RimeGetContext(_session, ref ctx) == RimeNative.False) return;

            var comp = ctx.composition;
            if (comp.preedit != IntPtr.Zero && comp.length > 0)
            {
                // length and cursor_pos are UTF-8 byte offsets.
                var bytes = new byte[comp.length];
                Marshal.Copy(comp.preedit, bytes, 0, comp.length);
                s.Preedit = Encoding.UTF8.GetString(bytes);
                s.CaretIndex = Encoding.UTF8.GetCharCount(bytes, 0, Math.Max(0, Math.Min(comp.cursor_pos, comp.length)));
            }

            var menu = ctx.menu;
            string selectKeys = RimeNative.FromUtf8(menu.select_keys);
            int stride = Marshal.SizeOf<RimeNative.RimeCandidate>();
            for (int i = 0; i < menu.num_candidates; i++)
            {
                var c = Marshal.PtrToStructure<RimeNative.RimeCandidate>(menu.candidates + i * stride);
                string label;
                if (ctx.select_labels != IntPtr.Zero)
                    label = RimeNative.FromUtf8(Marshal.ReadIntPtr(ctx.select_labels, i * IntPtr.Size));
                else if (selectKeys != null && i < selectKeys.Length)
                    label = selectKeys[i].ToString();
                else
                    label = ((i + 1) % 10).ToString();
                candidates.Add(new RimeCandidateItem(label, RimeNative.FromUtf8(c.text) ?? "", RimeNative.FromUtf8(c.comment) ?? ""));
            }
            s.HighlightedIndex = menu.highlighted_candidate_index;
            s.PageNo = menu.page_no;
            s.IsLastPage = menu.is_last_page != RimeNative.False;

            RimeNative.RimeFreeContext(ref ctx);
        }

        private static IntPtr Utf8(string s) => Marshal.StringToCoTaskMemUTF8(s);

        private static void OnNotification(IntPtr contextObject, UIntPtr sessionId, IntPtr messageType, IntPtr messageValue)
        {
            // Called from librime threads; hand over to the main thread.
            PendingNotifications.Enqueue(new KeyValuePair<string, string>(
                RimeNative.FromUtf8(messageType) ?? "", RimeNative.FromUtf8(messageValue) ?? ""));
        }
    }
}
