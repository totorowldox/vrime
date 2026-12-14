using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Valve.VR;
using Vrime.Keyboard;

namespace Vrime.Overlay
{
    /// <summary>Where the keyboard sits in tracking space; maps keyboard UVs to points on it.</summary>
    internal readonly struct OverlayPlane
    {
        // Cursor dots float this far in front of the keyboard so they never z-fight with it.
        internal const float CursorLift = 0.002f;

        internal readonly Vector3 Center, Right, Up, Normal;

        private OverlayPlane(Vector3 center, Vector3 right, Vector3 up, Vector3 normal)
        {
            Center = center;
            Right = right;
            Up = up;
            Normal = normal;
        }

        /// <summary>
        /// Places the keyboard in front of the head, facing it. All math in OpenVR tracking space:
        /// right-handed, +Y up, the HMD looks down its -Z. Looking straight up or down falls back to -Z.
        /// </summary>
        internal static OverlayPlane InFrontOf(HmdMatrix34_t head, Placement placement)
        {
            var position = new Vector3(head.m3, head.m7, head.m11);
            var forward = new Vector3(-head.m2, 0f, -head.m10);
            forward = forward.LengthSquared() > 1e-4f ? Vector3.Normalize(forward) : -Vector3.UnitZ;
            var center = position + forward * (placement.DistanceCm / 100f) - Vector3.UnitY * (placement.DropCm / 100f);

            // The overlay's visible face points along its +Z; aim it at the user, then tilt.
            var z = -forward;
            var y = Vector3.UnitY;
            var tilt = placement.TiltDegrees * MathF.PI / 180f;
            var normal = z * MathF.Cos(tilt) + y * MathF.Sin(tilt);
            var up = y * MathF.Cos(tilt) - z * MathF.Sin(tilt);
            return new OverlayPlane(center, Vector3.Cross(up, normal), up, normal);
        }

        /// <summary>The point at keyboard UV (0..1, v up) lifted off the surface by <paramref name="lift"/>.</summary>
        internal Vector3 PointAt(Vector2 uv, float widthMeters, float heightMeters, float lift = 0f) =>
            Center + Right * ((uv.X - 0.5f) * widthMeters) + Up * ((uv.Y - 0.5f) * heightMeters) + Normal * lift;

        internal HmdMatrix34_t Pose(Vector3 position) => new HmdMatrix34_t
        {
            m0 = Right.X, m1 = Up.X, m2 = Normal.X, m3 = position.X,
            m4 = Right.Y, m5 = Up.Y, m6 = Normal.Y, m7 = position.Y,
            m8 = Right.Z, m9 = Up.Z, m10 = Normal.Z, m11 = position.Z,
        };
    }

    /// <summary>
    /// Shows the keyboard as a SteamVR overlay on top of any VR app and drives it with controller laser
    /// pointers. Owns only the overlay and cursor resources, their placement and the status text; the
    /// connection lives in <see cref="SteamVrSession"/>, the controllers in <see cref="VrInput"/> and the
    /// view (never disposed here) with the caller. The desktop keyboard keeps working whenever SteamVR is
    /// missing, restarting or failing: nothing here throws for that. UI thread only.
    /// </summary>
    internal sealed class VrOverlay : IDisposable
    {
        private const string OverlayKey = "vrime.keyboard";
        private static readonly Color[] CursorColors = { Color.FromRgb(0x4d, 0xd0, 0xe1), Color.FromRgb(0xff, 0xa7, 0x26) };

        private readonly Lazy<KeyboardView> _view;
        private readonly SteamVrSession _session;
        private Placement _placement;
        private VrInput _input;
        private bool _viewHooked;
        private ulong _overlay;
        private readonly ulong[] _cursors = new ulong[VrInput.HandCount];
        private readonly TrackedDevicePose_t[] _hmdPose = new TrackedDevicePose_t[1];
        private OverlayPlane _plane;
        private bool _placed;
        // The latest failed overlay call; cleared when that same call next succeeds.
        private SteamVrFailure? _fault;

        private float WidthMeters => _placement.WidthCm / 100f;

        internal event Action ConnectionChanged;
        /// <summary>Raised when SteamVR quits and this process, launched by SteamVR, must exit.</summary>
        internal event Action SteamVRQuit;
        private bool _captureTriggers;
        private FeedbackLevel _hapticStrength;
        internal bool? TriggerPermission => Ready ? _session.TriggerPermission : null;
        internal EVRInputError PriorityError => _input?.PriorityError ?? EVRInputError.None;
        internal event Action CaptureStatusChanged;

        public bool Ready => _session.IsReady;
        public bool IsVisible { get; private set; }

        internal VrOverlay(Lazy<KeyboardView> view, Placement placement, bool exitWithSteamVR)
        {
            ArgumentNullException.ThrowIfNull(view);
            ArgumentNullException.ThrowIfNull(placement);
            _view = view;
            _placement = placement;
            _session = new SteamVrSession(exitWithSteamVR);
            _session.Opened += CreateResources;
            _session.Closing += DestroyResources;
            _session.ConnectionChanged += () => ConnectionChanged?.Invoke();
            _session.QuitRequested += () => SteamVRQuit?.Invoke();
            _session.TriggerPermissionChanged += () => CaptureStatusChanged?.Invoke();
        }

        internal void ConfigureInput(bool captureTriggers, FeedbackLevel hapticStrength)
        {
            _captureTriggers = captureTriggers;
            _hapticStrength = hapticStrength;
            _input?.SetHapticStrength(hapticStrength);
        }

        public string Status => _session.State switch
        {
            SteamVrState.NotStarted => Ui.T("SteamVR not started", "SteamVR 未启动", "SteamVR 尚未啟動"),
            SteamVrState.WaitingForServer => Ui.T("Waiting for SteamVR · Desktop keyboard available",
                "等待 SteamVR · 可使用桌面键盘", "等待 SteamVR · 可使用桌面鍵盤"),
            SteamVrState.Retrying => RetryingStatus(_session.Failure.GetValueOrDefault()),
            SteamVrState.Ready => ReadyStatus(),
            SteamVrState.Disconnected => Ui.T("SteamVR disconnected · Waiting for SteamVR", "SteamVR 已断开 · 等待连接", "SteamVR 已中斷連線 · 等待連線"),
            SteamVrState.ShuttingDown => Ui.T("SteamVR shutting down · Waiting for restart", "SteamVR 正在关闭 · 等待重启", "SteamVR 正在關閉 · 等待重新啟動"),
            _ => Ui.T("SteamVR quit · Exiting", "SteamVR 已退出 · 正在退出", "SteamVR 已結束 · 正在結束"),
        };

        private static string RetryingStatus(SteamVrFailure failure)
        {
            if (failure.Call == SteamVrSession.InitCall)
                return Ui.T($"SteamVR unavailable ({failure.Error}); retrying", $"SteamVR 不可用（{failure.Error}），正在重试", $"SteamVR 無法使用（{failure.Error}），正在重試");
            var text = Describe(failure);
            return Ui.T($"{text} · Retrying", $"{text} · 正在重试", $"{text} · 正在重試");
        }

        private string ReadyStatus()
        {
            var failure = _fault ?? _input?.Failure ?? _session.RegistrationFailure;
            if (failure == null && PriorityError != EVRInputError.None)
                failure = new SteamVrFailure("Trigger priority", PriorityError.ToString());
            if (failure is not { } problem)
                return Ui.T("SteamVR ready; double-press the left B/Y/menu button to open",
                    "SteamVR 已就绪，双击左手柄 B/Y/菜单键打开键盘", "SteamVR 已就緒，按兩下左手控制器的 B/Y/選單鍵開啟鍵盤");
            var text = Describe(problem);
            return Ui.T($"SteamVR connected · {text}", $"SteamVR 已连接 · {text}", $"SteamVR 已連線 · {text}");
        }

        private static string Describe(SteamVrFailure failure) =>
            Ui.T($"{failure.Call} failed: {failure.Error}", $"{failure.Call} 失败：{failure.Error}", $"{failure.Call} 失敗：{failure.Error}");

        public void Dispose()
        {
            if (_viewHooked) _view.Value.HideRequested -= Hide;
            _viewHooked = false;
            _session.Dispose();
        }

        // Session callback: overlays and controller actions for a fresh SteamVR connection.
        // Throwing SteamVrException makes the session release everything and retry.
        private void CreateResources()
        {
            _fault = null;
            _placed = false;
            _overlay = CreateOverlay(OverlayKey, "vrime");
            SteamVrSession.Check(OpenVR.Overlay.SetOverlayWidthInMeters(_overlay, WidthMeters), "SetOverlayWidthInMeters");

            for (var hand = 0; hand < _cursors.Length; hand++)
            {
                var cursor = CreateOverlay($"{OverlayKey}.cursor{hand}", $"vrime cursor {hand}");
                _cursors[hand] = cursor;
                SteamVrSession.Check(OpenVR.Overlay.SetOverlayWidthInMeters(cursor, _placement.CursorMm / 1000f), "SetOverlayWidthInMeters");
                SteamVrSession.Check(OpenVR.Overlay.SetOverlaySortOrder(cursor, 1), "SetOverlaySortOrder");
                SetRaw(cursor, CreateDot(32, CursorColors[hand]), 32, 32);
            }
            _input = new VrInput();
            _input.SetHapticStrength(_hapticStrength);
        }

        // Session callback: runs before OpenVR shuts down. A dead vrserver already dropped the overlays.
        private void DestroyResources(bool serverAlive)
        {
            IsVisible = false;
            _input = null;
            if (_view.IsValueCreated)
                for (var hand = 0; hand < _cursors.Length; hand++) _view.Value.SetPointer(hand, null);
            for (var hand = 0; hand < _cursors.Length; hand++)
            {
                if (serverAlive && _cursors[hand] != 0) OpenVR.Overlay.DestroyOverlay(_cursors[hand]);
                _cursors[hand] = 0;
            }
            if (serverAlive && _overlay != 0) OpenVR.Overlay.DestroyOverlay(_overlay);
            _overlay = 0;
        }

        public void Tick()
        {
            _session.Tick();
            // A view created later (by the desktop window) must pick up the connection's adapter and Hide request.
            if (_view.IsValueCreated) Attach();
            if (!Ready) return;

            bool dashboard = OpenVR.Overlay.IsDashboardVisible();
            var previousError = PriorityError;
            _input.Poll(_captureTriggers && TriggerPermission == true, dashboard);
            if (_input.TogglePressed)
            {
                if (IsVisible) Hide();
                else Show();
            }

            for (var hand = 0; hand < VrInput.HandCount; hand++)
            {
                // A hidden overlay still needs the release of a captured Hide press.
                bool tracked = _input.TryGetRay(hand, out var ray);
                var uv = tracked && IsVisible ? Intersect(ray) : null;
                _input.UpdateTrigger(hand, uv.HasValue, tracked);
                if (!IsVisible) continue;
                var view = _view.Value;
                view.SetPointer(hand, uv);
                PlaceCursor(hand, uv);
                if (!_input.ClickDown(hand)) view.Release(hand);
                if (_input.ClickPressed(hand) && view.Press(hand)) ScheduleKeyPulse(hand);
            }
            _input.CommitHover(IsVisible);
            if (PriorityError != previousError) CaptureStatusChanged?.Invoke();
        }

        internal void ScheduleKeyPulse(int pointer)
        {
            if ((uint)pointer < VrInput.HandCount) _input.ScheduleKeyPulse(pointer);
        }

        /// <summary>Opens the keyboard in front of the head. False (see <see cref="Status"/>) when not connected or SteamVR refused.</summary>
        public bool Show()
        {
            if (!Ready) return false;
            Attach().Render();
            if (!Submit() || !PlaceInFrontOfHead()) return false;
            if (!Ok(OpenVR.Overlay.ShowOverlay(_overlay), "ShowOverlay")) return false;
            IsVisible = true;
            return true;
        }

        public void Hide()
        {
            if (!Ready) return;
            if (!Ok(OpenVR.Overlay.HideOverlay(_overlay), "HideOverlay")) return;
            IsVisible = false;
            for (var hand = 0; hand < _cursors.Length; hand++)
            {
                if (_view.IsValueCreated) _view.Value.SetPointer(hand, null);
                PlaceCursor(hand, null);
            }
        }

        /// <summary>Pushes the view's current texture to the overlay. False when not connected or SteamVR refused it.</summary>
        public bool Submit()
        {
            if (!Ready) return false;
            var texture = Attach().Texture;
            return Ok(OpenVR.Overlay.SetOverlayTexture(_overlay, ref texture), "SetOverlayTexture");
        }

        // Applies the connection's adapter, which the view needs before it can render for SteamVR, and wires HideRequested once.
        private KeyboardView Attach()
        {
            var view = _view.Value;
            if (!_viewHooked)
            {
                view.HideRequested += Hide;
                _viewHooked = true;
            }
            view.SetAdapter(_session.Adapter);
            return view;
        }

        private static ulong CreateOverlay(string key, string name)
        {
            ulong handle = 0;
            var error = OpenVR.Overlay.CreateOverlay(key, name, ref handle);
            // A previous run that died without cleanup can leave the key registered.
            if (error == EVROverlayError.KeyInUse) error = OpenVR.Overlay.FindOverlay(key, ref handle);
            SteamVrSession.Check(error, $"CreateOverlay {key}");
            return handle;
        }

        internal bool? AutoLaunch => _session.AutoLaunch;

        /// <summary>Throws InvalidOperationException with a localized message when SteamVR is not connected or refuses.</summary>
        internal void SetAutoLaunch(bool enabled)
        {
            try
            {
                _session.SetAutoLaunch(enabled);
            }
            catch (SteamVrException e)
            {
                throw new InvalidOperationException(Ui.T("Other settings saved. SteamVR startup update failed: ",
                    "其他设置已保存，SteamVR 启动设置更新失败：", "其他設定已儲存，SteamVR 啟動設定更新失敗：") + e.Failure.Error, e);
            }
        }

        /// <summary>
        /// Applies new sizes and placement. Throws InvalidOperationException with a localized message if SteamVR
        /// refuses; the new placement is then still current, so the caller restores the old one by applying it again.
        /// </summary>
        internal void ApplyPlacement(Placement next)
        {
            ArgumentNullException.ThrowIfNull(next);
            if (next == _placement) return;
            _placement = next;
            if (!Ready) return;
            try
            {
                SteamVrSession.Check(OpenVR.Overlay.SetOverlayWidthInMeters(_overlay, WidthMeters), Ui.KeyboardWidth);
                foreach (var cursor in _cursors)
                    SteamVrSession.Check(OpenVR.Overlay.SetOverlayWidthInMeters(cursor, next.CursorMm / 1000f), Ui.CursorDiameter);
            }
            catch (SteamVrException e)
            {
                throw new InvalidOperationException(Describe(e.Failure), e);
            }
            if (IsVisible && !PlaceInFrontOfHead() && _fault is { } failure)
                throw new InvalidOperationException(Describe(failure));
        }

        private static void SetRaw(ulong overlay, byte[] rgba, int width, int height)
        {
            // SetOverlayRaw copies the pixels before returning; only used for the static cursor dots.
            var pin = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            try
            {
                SteamVrSession.Check(OpenVR.Overlay.SetOverlayRaw(overlay, pin.AddrOfPinnedObject(), (uint)width, (uint)height, 4), "SetOverlayRaw");
            }
            finally
            {
                pin.Free();
            }
        }

        // Records a failed call for Status and clears it when the same call succeeds again.
        private bool Ok(EVROverlayError error, string call)
        {
            if (error == EVROverlayError.None)
            {
                if (_fault is { } fault && fault.Call == call) _fault = null;
                return true;
            }
            _fault = new SteamVrFailure(call, error.ToString());
            return false;
        }

        // False when there is no HMD pose and the keyboard was never placed; otherwise keeps the previous placement on an invalid pose.
        private bool PlaceInFrontOfHead()
        {
            OpenVR.System.GetDeviceToAbsoluteTrackingPose(SteamVrSession.Origin, 0f, _hmdPose);
            if (_hmdPose[0].bPoseIsValid)
            {
                _plane = OverlayPlane.InFrontOf(_hmdPose[0].mDeviceToAbsoluteTracking, _placement);
                _placed = true;
                if (_fault?.Call == "GetDeviceToAbsoluteTrackingPose") _fault = null;
            }
            else if (!_placed)
            {
                _fault = new SteamVrFailure("GetDeviceToAbsoluteTrackingPose", "HMD pose unavailable");
                return false;
            }
            var t = _plane.Pose(_plane.Center);
            return Ok(OpenVR.Overlay.SetOverlayTransformAbsolute(_overlay, SteamVrSession.Origin, ref t), "SetOverlayTransformAbsolute");
        }

        private void PlaceCursor(int hand, Vector2? uv)
        {
            var cursor = _cursors[hand];
            if (uv is not { } p)
            {
                Ok(OpenVR.Overlay.HideOverlay(cursor), "HideOverlay cursor");
                return;
            }
            var heightMeters = WidthMeters * KeyboardGeometry.Height / KeyboardGeometry.Width;
            var t = _plane.Pose(_plane.PointAt(p, WidthMeters, heightMeters, OverlayPlane.CursorLift));
            if (Ok(OpenVR.Overlay.SetOverlayTransformAbsolute(cursor, SteamVrSession.Origin, ref t), "SetOverlayTransformAbsolute cursor"))
                Ok(OpenVR.Overlay.ShowOverlay(cursor), "ShowOverlay cursor");
        }

        private Vector2? Intersect(VrRay ray)
        {
            var parameters = new VROverlayIntersectionParams_t
            {
                vSource = new HmdVector3_t { v0 = ray.Origin.X, v1 = ray.Origin.Y, v2 = ray.Origin.Z },
                vDirection = new HmdVector3_t { v0 = ray.Direction.X, v1 = ray.Direction.Y, v2 = ray.Direction.Z },
                eOrigin = SteamVrSession.Origin,
            };
            var hit = new VROverlayIntersectionResults_t();
            if (!OpenVR.Overlay.ComputeOverlayIntersection(_overlay, ref parameters, ref hit)) return null;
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
    }
}
