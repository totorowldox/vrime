using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Numerics;
using System.Windows.Media;
using Valve.VR;
using Vrime.Keyboard;

namespace Vrime.Overlay
{
    /// <summary>
    /// Shows the keyboard as a SteamVR overlay on top of any VR app and drives it with
    /// controller laser pointers. Falls back to desktop-only when SteamVR is unavailable.
    /// </summary>
    public sealed class VrOverlay : IDisposable
    {
        private Placement _placement;
        private float WidthMeters => _placement.WidthCm / 100f;

        private const string OverlayKey = "vrime.keyboard";
        private const string AppKey = "vrime";
        private const ETrackingUniverseOrigin Origin = ETrackingUniverseOrigin.TrackingUniverseStanding;
        private static readonly string[] HandPaths = { "/user/hand/left", "/user/hand/right" };
        private static readonly Color[] CursorColors = { Color.FromRgb(0x4d, 0xd0, 0xe1), Color.FromRgb(0xff, 0xa7, 0x26) };

        private readonly VrimeController _controller;
        private KeyboardView _view;
        internal KeyboardView View
        {
            get
            {
                if (_view == null)
                {
                    _view = new KeyboardView(_controller);
                    _view.SetAdapter(_adapter);
                    _view.HideRequested += Hide;
                }
                return _view;
            }
        }
        private Process _server;
        private long _nextProbe;
        private bool _waitingForExit;
        // Steam counts SteamVR as running until every process it launched exits.
        private readonly bool _exitWithSteamVR;
        internal event Action ConnectionChanged;
        /// <summary>Raised when SteamVR quits and this process, launched by SteamVR, must exit.</summary>
        internal event Action SteamVRQuit;
        private bool _ready;
        private ulong _overlay;
        private readonly ulong[] _cursors = new ulong[HandPaths.Length];

        private int _adapter = -1;
        public bool Ready => _ready;

        private ulong _pointerAction;
        private ulong _clickAction;
        private ulong _toggleAction;
        private ulong _hapticAction;
        private readonly ulong[] _hands = new ulong[HandPaths.Length];
        private readonly bool[] _clickWasDown = new bool[HandPaths.Length];
        private bool _toggleWasDown;
        private VRActiveActionSet_t[] _activeSets;

        private readonly TrackedDevicePose_t[] _hmdPose = new TrackedDevicePose_t[1];
        // Keyboard placement in tracking space, kept to place the cursor overlays on it.
        private Vector3 _center, _right, _up, _normal;

        public bool IsVisible { get; private set; }
        private (string English, string Simplified, string Traditional) _status =
            ("SteamVR not started", "SteamVR 未启动", "SteamVR 尚未啟動");
        public string Status => Ui.T(_status.English, _status.Simplified, _status.Traditional);

        internal VrOverlay(VrimeController controller, bool exitWithSteamVR)
        {
            _controller = controller;
            _placement = controller.Current.Overlay;
            _exitWithSteamVR = exitWithSteamVR;
        }

        private void TryConnect()
        {
            if (Environment.TickCount64 < _nextProbe) return;
            _nextProbe = Environment.TickCount64 + 3000;
            if (_waitingForExit)
            {
                if (!_server.HasExited) return;
                _waitingForExit = false;
            }
            _server?.Dispose();
            _server = null;
            // OpenVR.Init would launch SteamVR; only attach when it is already running.
            using var self = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcessesByName("vrserver"))
            {
                if (_server == null && !process.HasExited && process.SessionId == self.SessionId)
                    _server = process;
                else process.Dispose();
            }
            if (_server == null)
            {
                _status = ("Waiting for SteamVR · Desktop keyboard available", "等待 SteamVR · 可使用桌面键盘", "等待 SteamVR · 可使用桌面鍵盤");
                return;
            }

            var initError = EVRInitError.None;
            OpenVR.Init(ref initError, EVRApplicationType.VRApplication_Overlay);
            if (initError != EVRInitError.None)
            {
                _status = ($"SteamVR unavailable ({initError}); retrying", $"SteamVR 不可用（{initError}），正在重试", $"SteamVR 無法使用（{initError}），正在重試");
                return;
            }

            try
            {
                int adapter = -1;
                OpenVR.System.GetDXGIOutputInfo(ref adapter);
                _adapter = adapter;
                _view?.SetAdapter(adapter);
                CreateOverlays();
                RegisterWithSteamVR();
                InitInput();
            }
            catch (Exception e)
            {
                _status = ($"{e.Message} · Retrying", $"{e.Message} · 正在重试", $"{e.Message} · 正在重試");
                ReleaseSession(true);
                return;
            }

            _ready = true;
            _status = ("SteamVR ready; double-press the left B/Y/menu button to open",
                "SteamVR 已就绪，双击左手柄 B/Y/菜单键打开键盘", "SteamVR 已就緒，按兩下左手控制器的 B/Y/選單鍵開啟鍵盤");
            ConnectionChanged?.Invoke();
        }

        public void Dispose()
        {
            if (_view != null) _view.HideRequested -= Hide;
            if (_ready) ReleaseSession(!_server.HasExited);
            _view?.Dispose();
            _server?.Dispose();
        }

        private void ReleaseSession(bool serverAlive)
        {
            bool connected = _ready;
            _ready = false;
            IsVisible = false;
            _toggleWasDown = false;
            Array.Clear(_clickWasDown);
            for (int hand = 0; hand < _cursors.Length; hand++)
            {
                _view?.SetPointer(hand, null);
                if (serverAlive && _cursors[hand] != 0) OpenVR.Overlay.DestroyOverlay(_cursors[hand]);
                _cursors[hand] = 0;
            }
            if (serverAlive && _overlay != 0) OpenVR.Overlay.DestroyOverlay(_overlay);
            _overlay = 0;
            OpenVR.Shutdown();
            _adapter = -1;
            _view?.SetAdapter(-1);
            _nextProbe = Environment.TickCount64 + 3000;
            if (connected) ConnectionChanged?.Invoke();
        }

        public void Tick()
        {
            if (!_ready)
            {
                TryConnect();
                return;
            }
            if (_server.HasExited)
            {
                _status = ("SteamVR disconnected · Waiting for SteamVR", "SteamVR 已断开 · 等待连接", "SteamVR 已中斷連線 · 等待連線");
                ReleaseSession(false);
                return;
            }
            PollEvents();
            if (!_ready) return;
            OpenVR.Input.UpdateActionState(_activeSets, (uint)Marshal.SizeOf<VRActiveActionSet_t>());

            var toggle = IsDown(_toggleAction, OpenVR.k_ulInvalidInputValueHandle);
            if (toggle && !_toggleWasDown)
            {
                if (IsVisible) Hide();
                else Show();
            }
            _toggleWasDown = toggle;

            if (!IsVisible) return;
            for (var hand = 0; hand < _hands.Length; hand++)
            {
                var uv = Intersect(hand);
                _view.SetPointer(hand, uv);
                PlaceCursor(hand, uv);
                var down = IsDown(_clickAction, _hands[hand]);
                if (!down && _clickWasDown[hand]) _view.Release(hand);
                if (down && !_clickWasDown[hand] && _view.Press(hand))
                    OpenVR.Input.TriggerHapticVibrationAction(_hapticAction, 0f, 0.02f, 150f, 0.4f, _hands[hand]);
                if (!IsVisible) return;
                _clickWasDown[hand] = down;
            }
        }

        public void Show()
        {
            if (!_ready) return;
            View.Render();
            Submit();
            PlaceInFrontOfHead();
            OpenVR.Overlay.ShowOverlay(_overlay);
            IsVisible = true;
        }

        public void Hide()
        {
            if (!_ready) return;
            OpenVR.Overlay.HideOverlay(_overlay);
            IsVisible = false;
            for (var hand = 0; hand < _hands.Length; hand++)
            {
                _view?.SetPointer(hand, null);
                PlaceCursor(hand, null);
            }
        }

        private void CreateOverlays()
        {
            _overlay = CreateOverlay(OverlayKey, "vrime");
            Check(OpenVR.Overlay.SetOverlayWidthInMeters(_overlay, WidthMeters), "SetOverlayWidthInMeters");

            for (var hand = 0; hand < _cursors.Length; hand++)
            {
                var cursor = CreateOverlay($"{OverlayKey}.cursor{hand}", $"vrime cursor {hand}");
                _cursors[hand] = cursor;
                Check(OpenVR.Overlay.SetOverlayWidthInMeters(cursor, _placement.CursorMm / 1000f), "SetOverlayWidthInMeters");
                Check(OpenVR.Overlay.SetOverlaySortOrder(cursor, 1), "SetOverlaySortOrder");
                SetRaw(cursor, CreateDot(32, CursorColors[hand]), 32, 32);
            }
        }

        private static ulong CreateOverlay(string key, string name)
        {
            ulong handle = 0;
            var error = OpenVR.Overlay.CreateOverlay(key, name, ref handle);
            // A previous run that died without cleanup can leave the key registered.
            if (error == EVROverlayError.KeyInUse) error = OpenVR.Overlay.FindOverlay(key, ref handle);
            Check(error, $"CreateOverlay {key}");
            return handle;
        }

        internal bool? AutoLaunch => _ready && OpenVR.Applications.IsApplicationInstalled(AppKey)
            ? OpenVR.Applications.GetApplicationAutoLaunch(AppKey) : null;

        internal void SetAutoLaunch(bool enabled)
        {
            var error = OpenVR.Applications.SetApplicationAutoLaunch(AppKey, enabled);
            if (error != EVRApplicationError.None)
                throw new InvalidOperationException(Ui.T("Other settings saved. SteamVR startup update failed: ",
                    "其他设置已保存，SteamVR 启动设置更新失败：", "其他設定已儲存，SteamVR 啟動設定更新失敗：") + error);
        }

        internal void ApplyPlacement(Placement next)
        {
            if (next == _placement) return;
            _placement = next;
            if (!_ready) return;
            Check(OpenVR.Overlay.SetOverlayWidthInMeters(_overlay, WidthMeters), Ui.KeyboardWidth);
            foreach (var cursor in _cursors)
                Check(OpenVR.Overlay.SetOverlayWidthInMeters(cursor, next.CursorMm / 1000f), Ui.CursorDiameter);
            if (IsVisible) PlaceInFrontOfHead();
        }

        private static void RegisterWithSteamVR()
        {
            var apps = OpenVR.Applications;
            var wasInstalled = apps.IsApplicationInstalled(AppKey);
            // Re-adding every start keeps the registered path right if the player was moved.
            var manifest = Path.Combine(AppContext.BaseDirectory, "SteamVR", "vrime.vrmanifest");
            var error = apps.AddApplicationManifest(manifest, false);
            if (error != EVRApplicationError.None)
            {
                System.Diagnostics.Trace.TraceWarning($"AddApplicationManifest failed: {error}");
                return;
            }
            // Enable autostart only on first registration; afterwards the user's SteamVR setting wins.
            if (!wasInstalled) apps.SetApplicationAutoLaunch(AppKey, true);
            // When started by hand rather than by SteamVR, tie this process to the app key.
            // Fails harmlessly if SteamVR already identified the process when launching it.
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            apps.IdentifyApplication((uint)self.Id, AppKey);
        }

        private void InitInput()
        {
            var input = OpenVR.Input;
            var manifest = Path.Combine(AppContext.BaseDirectory, "SteamVR", "actions.json");
            Check(input.SetActionManifestPath(manifest), "SetActionManifestPath");

            ulong actionSet = 0;
            Check(input.GetActionSetHandle("/actions/vrime", ref actionSet), "GetActionSetHandle");
            Check(input.GetActionHandle("/actions/vrime/in/pointer", ref _pointerAction), "GetActionHandle pointer");
            Check(input.GetActionHandle("/actions/vrime/in/click", ref _clickAction), "GetActionHandle click");
            Check(input.GetActionHandle("/actions/vrime/in/toggle", ref _toggleAction), "GetActionHandle toggle");
            Check(input.GetActionHandle("/actions/vrime/out/haptic", ref _hapticAction), "GetActionHandle haptic");
            for (var i = 0; i < HandPaths.Length; i++)
                Check(input.GetInputSourceHandle(HandPaths[i], ref _hands[i]), "GetInputSourceHandle");

            _activeSets = new[]
            {
                new VRActiveActionSet_t { ulActionSet = actionSet, ulRestrictedToDevice = OpenVR.k_ulInvalidInputValueHandle },
            };
        }

        public void Submit()
        {
            if (!_ready) return;
            var texture = View.Texture;
            var error = OpenVR.Overlay.SetOverlayTexture(_overlay, ref texture);
            if (error != EVROverlayError.None) _status = ($"SetOverlayTexture failed: {error}", $"SetOverlayTexture 失败：{error}", $"SetOverlayTexture 失敗：{error}");
        }

        private void SetRaw(ulong overlay, byte[] rgba, int width, int height)
        {
            // SetOverlayRaw copies the pixels before returning; only used for the static cursor dots.
            var pin = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            try
            {
                var error = OpenVR.Overlay.SetOverlayRaw(overlay, pin.AddrOfPinnedObject(), (uint)width, (uint)height, 4);
                if (error != EVROverlayError.None)
                {
                if (error != EVROverlayError.None) _status = ($"SetOverlayRaw failed: {error}", $"SetOverlayRaw 失败：{error}", $"SetOverlayRaw 失敗：{error}");
                }
            }
            finally
            {
                pin.Free();
            }
        }

        private void PollEvents()
        {
            var ev = new VREvent_t();
            var size = (uint)Marshal.SizeOf<VREvent_t>();
            while (OpenVR.System.PollNextEvent(ref ev, size))
            {
                if ((EVREventType)ev.eventType != EVREventType.VREvent_Quit) continue;
                if (_exitWithSteamVR)
                {
                    OpenVR.System.AcknowledgeQuit_Exiting();
                    ReleaseSession(false);
                    SteamVRQuit?.Invoke();
                    return;
                }
                // Started by hand: stay in the tray. Acknowledging would promise SteamVR that this process exits.
                _status = ("SteamVR shutting down · Waiting for restart", "SteamVR 正在关闭 · 等待重启", "SteamVR 正在關閉 · 等待重新啟動");
                _waitingForExit = true;
                ReleaseSession(false);
                return;
            }
        }

        private void PlaceInFrontOfHead()
        {
            OpenVR.System.GetDeviceToAbsoluteTrackingPose(Origin, 0f, _hmdPose);
            if (!_hmdPose[0].bPoseIsValid) return; // keep the previous placement

            // All math in OpenVR tracking space: right-handed, +Y up, the HMD looks down -Z.
            var m = _hmdPose[0].mDeviceToAbsoluteTracking;
            var head = new Vector3(m.m3, m.m7, m.m11);
            var forward = new Vector3(-m.m2, 0f, -m.m10);
            forward = forward.LengthSquared() > 1e-4f ? Vector3.Normalize(forward) : -Vector3.UnitZ;
            _center = head + forward * (_placement.DistanceCm / 100f) - Vector3.UnitY * (_placement.DropCm / 100f);

            // The overlay's visible face points along its +Z; aim it at the user, then tilt.
            var z = -forward;
            var y = Vector3.UnitY;
            var tilt = _placement.TiltDegrees * MathF.PI / 180f;
            _normal = z * MathF.Cos(tilt) + y * MathF.Sin(tilt);
            _up = y * MathF.Cos(tilt) - z * MathF.Sin(tilt);
            _right = Vector3.Cross(_up, _normal);

            var t = Pose(_center);
            OpenVR.Overlay.SetOverlayTransformAbsolute(_overlay, Origin, ref t);
        }

        private void PlaceCursor(int hand, Vector2? uv)
        {
            var cursor = _cursors[hand];
            if (uv is not { } p)
            {
                OpenVR.Overlay.HideOverlay(cursor);
                return;
            }
            var heightMeters = WidthMeters * KeyboardView.Height / KeyboardView.Width;
            // Slightly in front of the keyboard so it never z-fights with it.
            var position = _center + _right * ((p.X - 0.5f) * WidthMeters) + _up * ((p.Y - 0.5f) * heightMeters) + _normal * 0.002f;
            var t = Pose(position);
            OpenVR.Overlay.SetOverlayTransformAbsolute(cursor, Origin, ref t);
            OpenVR.Overlay.ShowOverlay(cursor);
        }

        private HmdMatrix34_t Pose(Vector3 position) => new HmdMatrix34_t
        {
            m0 = _right.X, m1 = _up.X, m2 = _normal.X, m3 = position.X,
            m4 = _right.Y, m5 = _up.Y, m6 = _normal.Y, m7 = position.Y,
            m8 = _right.Z, m9 = _up.Z, m10 = _normal.Z, m11 = position.Z,
        };

        private Vector2? Intersect(int hand)
        {
            var pose = new InputPoseActionData_t();
            var error = OpenVR.Input.GetPoseActionDataForNextFrame(_pointerAction, Origin, ref pose,
                (uint)Marshal.SizeOf<InputPoseActionData_t>(), _hands[hand]);
            if (error != EVRInputError.None || !pose.bActive || !pose.pose.bPoseIsValid) return null;

            var m = pose.pose.mDeviceToAbsoluteTracking;
            var ray = new VROverlayIntersectionParams_t
            {
                vSource = new HmdVector3_t { v0 = m.m3, v1 = m.m7, v2 = m.m11 },
                vDirection = new HmdVector3_t { v0 = -m.m2, v1 = -m.m6, v2 = -m.m10 },
                eOrigin = Origin,
            };
            var hit = new VROverlayIntersectionResults_t();
            if (!OpenVR.Overlay.ComputeOverlayIntersection(_overlay, ref ray, ref hit)) return null;
            return new Vector2(hit.vUVs.v0, hit.vUVs.v1);
        }

        private static byte[] CreateDot(int size, Color color)
        {
            var rgba = new byte[size * size * 4];
            var r = size / 2f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                var i = (y * size + x) * 4;
                rgba[i] = color.R;
                rgba[i + 1] = color.G;
                rgba[i + 2] = color.B;
                rgba[i + 3] = (byte)(Math.Clamp(r - d, 0f, 1f) * 255); // 1px anti-aliased edge
            }
            return rgba;
        }

        private static bool IsDown(ulong action, ulong restrictTo)
        {
            var data = new InputDigitalActionData_t();
            var error = OpenVR.Input.GetDigitalActionData(action, ref data, (uint)Marshal.SizeOf<InputDigitalActionData_t>(), restrictTo);
            return error == EVRInputError.None && data.bActive && data.bState;
        }

        private static void Check(EVROverlayError error, string call)
        {
            if (error != EVROverlayError.None) throw new InvalidOperationException(call + Ui.T(" failed: ", " 失败：", " 失敗：") + error);
        }

        private static void Check(EVRInputError error, string call)
        {
            if (error != EVRInputError.None) throw new InvalidOperationException(call + Ui.T(" failed: ", " 失败：", " 失敗：") + error);
        }
    }
}
