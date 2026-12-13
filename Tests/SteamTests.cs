using System;
using System.Numerics;
using Valve.VR;
using Vrime.Overlay;

namespace Vrime.Tests
{
    internal static class SteamTests
    {
        internal static void Run()
        {
            PlaneFacesUserFromHeadPose();
            PlaneFollowsHeadYaw();
            PlaneIgnoresHeadPitch();
            PlaneFallsBackWhenLookingStraightDown();
            PlaneTiltRaisesFaceTowardsUp();
            PointAtMapsUvToKeyboardAxes();
            PoseMatrixRoundTripsAxes();
            EdgesReportOnlyTransitions();
            ChecksThrowOnlyOnErrors();
            SessionStartsDisconnectedAndStaysUsable();
        }

        private static readonly Placement NoTilt = new Placement { DistanceCm = 70, DropCm = 30, TiltDegrees = 0 };

        private static HmdMatrix34_t Head(float x, float y, float z, float m2, float m6, float m10) => new HmdMatrix34_t
        {
            m0 = 1, m1 = 0, m2 = m2, m3 = x,
            m4 = 0, m5 = 1, m6 = m6, m7 = y,
            m8 = 0, m9 = 0, m10 = m10, m11 = z,
        };

        private static void Near(Vector3 expected, Vector3 actual)
        {
            Check.True(Vector3.Distance(expected, actual) < 1e-4f);
        }

        private static void PlaneFacesUserFromHeadPose()
        {
            // The HMD looks down -Z in its own frame; with no rotation the keyboard sits in front along -Z, facing +Z.
            var plane = OverlayPlane.InFrontOf(Head(1f, 1.6f, 2f, 0, 0, 1), NoTilt);
            Near(new Vector3(1f, 1.3f, 1.3f), plane.Center);
            Near(Vector3.UnitZ, plane.Normal);
            Near(Vector3.UnitY, plane.Up);
            Near(Vector3.UnitX, plane.Right);
        }

        private static void PlaneFollowsHeadYaw()
        {
            // Head turned to look down -X: device +Z axis is world +X.
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 1, 0, 0), NoTilt);
            Near(new Vector3(-0.7f, 1.3f, 0f), plane.Center);
            Near(Vector3.UnitX, plane.Normal);
            Near(-Vector3.UnitZ, plane.Right);
        }

        private static void PlaneIgnoresHeadPitch()
        {
            // Looking down at 45 degrees: the keyboard stays at the same height and distance as when level.
            float s = MathF.Sqrt(0.5f);
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 0, s, s), NoTilt);
            Near(new Vector3(0f, 1.3f, -0.7f), plane.Center);
            Near(Vector3.UnitZ, plane.Normal);
        }

        private static void PlaneFallsBackWhenLookingStraightDown()
        {
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 0, 1, 0), NoTilt);
            Check.True(!float.IsNaN(plane.Center.X + plane.Center.Y + plane.Center.Z));
            Near(new Vector3(0f, 1.3f, -0.7f), plane.Center);
        }

        private static void PlaneTiltRaisesFaceTowardsUp()
        {
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 0, 0, 1), new Placement { DistanceCm = 70, DropCm = 30, TiltDegrees = 90 });
            Near(Vector3.UnitY, plane.Normal);
            Near(-Vector3.UnitZ, plane.Up);
            Near(Vector3.UnitX, plane.Right);
        }

        private static void PointAtMapsUvToKeyboardAxes()
        {
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 0, 0, 1), NoTilt);
            Near(plane.Center, plane.PointAt(new Vector2(0.5f, 0.5f), 0.8f, 0.4f));
            Near(plane.Center + Vector3.UnitX * 0.4f, plane.PointAt(new Vector2(1f, 0.5f), 0.8f, 0.4f));
            Near(plane.Center - Vector3.UnitY * 0.2f, plane.PointAt(new Vector2(0.5f, 0f), 0.8f, 0.4f));
            Near(plane.Center + Vector3.UnitZ * OverlayPlane.CursorLift,
                plane.PointAt(new Vector2(0.5f, 0.5f), 0.8f, 0.4f, OverlayPlane.CursorLift));
        }

        private static void PoseMatrixRoundTripsAxes()
        {
            var plane = OverlayPlane.InFrontOf(Head(0f, 1.6f, 0f, 1, 0, 0), new Placement { DistanceCm = 70, DropCm = 30, TiltDegrees = 30 });
            var m = plane.Pose(new Vector3(7, 8, 9));
            Near(plane.Right, new Vector3(m.m0, m.m4, m.m8));
            Near(plane.Up, new Vector3(m.m1, m.m5, m.m9));
            Near(plane.Normal, new Vector3(m.m2, m.m6, m.m10));
            Near(new Vector3(7, 8, 9), new Vector3(m.m3, m.m7, m.m11));
        }

        private static void EdgesReportOnlyTransitions()
        {
            var edge = new ButtonEdge();
            edge.Update(false);
            Check.True(!edge.Pressed && !edge.Released && !edge.Down);
            edge.Update(true);
            Check.True(edge.Pressed && !edge.Released && edge.Down);
            edge.Update(true);
            Check.True(!edge.Pressed && !edge.Released && edge.Down);
            edge.Update(false);
            Check.True(!edge.Pressed && edge.Released && !edge.Down);
            edge.Update(false);
            Check.True(!edge.Pressed && !edge.Released);
        }

        private static void ChecksThrowOnlyOnErrors()
        {
            SteamVrSession.Check(EVROverlayError.None, "x");
            SteamVrSession.Check(EVRInputError.None, "x");
            SteamVrSession.Check(EVRApplicationError.None, "x");
            Check.Equal("KeyInUse", Throws(() => SteamVrSession.Check(EVROverlayError.KeyInUse, "CreateOverlay")).Failure.Error);
            Check.Equal("CreateOverlay", Throws(() => SteamVrSession.Check(EVROverlayError.KeyInUse, "CreateOverlay")).Failure.Call);
            Check.Equal("SetActionManifestPath", Throws(() => SteamVrSession.Check(EVRInputError.NoData, "SetActionManifestPath")).Failure.Call);
            Check.Equal("SetApplicationAutoLaunch", Throws(() => SteamVrSession.Check(EVRApplicationError.InvalidParameter, "SetApplicationAutoLaunch")).Failure.Call);
        }

        private static SteamVrException Throws(Action action)
        {
            try
            {
                action();
            }
            catch (SteamVrException e)
            {
                return e;
            }
            throw new InvalidOperationException("Expected SteamVrException");
        }

        private static void SessionStartsDisconnectedAndStaysUsable()
        {
            // Never ticked: no process probe and no OpenVR call may happen.
            using var session = new SteamVrSession(false);
            Check.Equal(SteamVrState.NotStarted, session.State);
            Check.True(!session.IsReady);
            Check.Equal(-1, session.Adapter);
            Check.True(session.AutoLaunch == null);
            Check.Equal("NotConnected", Throws(() => session.SetAutoLaunch(true)).Failure.Error);
        }
    }
}
