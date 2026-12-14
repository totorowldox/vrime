using Valve.VR;
using Vrime.Overlay;

namespace Vrime.Tests;

internal static class TriggerCaptureTests
{
    internal static void Run()
    {
        IndependentHands();
        HeldAcrossHide();
        ExistingInteraction();
        DashboardAndPermission();
        TrackingAndBindingLoss();
        HapticTiming();
    }

    private static void IndependentHands()
    {
        TriggerCapture left = default, right = default;
        left.Update(true, false, true, false, 0, 0);
        right.Update(true, false, false, false, 0, 0);
        Check.Equal(OpenVR.k_nActionSetOverlayGlobalPriorityMin, left.Priority(true));
        Check.Equal(0, right.Priority(true));
        left.Update(true, false, true, true, 1, 10);
        right.Update(true, false, true, false, 0, 10);
        Check.True(left.Pressed && !right.Pressed && right.Captured);
        left.Update(true, false, true, true, 1, 20);
        right.Update(true, false, true, true, 1, 20);
        Check.True(!left.Pressed && right.Pressed);
        left.Update(true, false, false, false, 0, 30);
        Check.True(!left.Captured && right.Captured);
    }

    private static void HeldAcrossHide()
    {
        TriggerCapture hand = default;
        hand.Update(true, false, true, false, 0, 0);
        hand.Leave();
        Check.True(!hand.Captured);
        hand.Update(true, false, true, false, 0, 10);
        hand.Update(true, false, true, false, 0.45f, 20);
        Check.True(hand.Captured && !hand.Pressed);
        hand.Update(true, false, true, true, 1, 30);
        Check.True(hand.Pressed);
        hand.Leave();
        hand.Update(true, false, false, true, 1, 40);
        Check.True(hand.Captured && !hand.Pressed);
        hand.Update(true, false, false, false, 0.4f, 50);
        Check.True(hand.Captured && !hand.Down);
        hand.Update(true, false, false, false, 0, 60);
        Check.Equal(0, hand.Priority(true));
    }

    private static void ExistingInteraction()
    {
        TriggerCapture hand = default;
        hand.Update(true, false, false, false, 0, 0);
        hand.Update(true, false, false, false, 0.6f, 5);
        hand.Update(true, false, true, true, 1, 10);
        Check.True(!hand.Captured && !hand.Pressed);
        hand.Update(true, false, true, false, 0, 20);
        Check.True(hand.Captured);
        hand.Update(true, false, true, true, 1, 30);
        Check.True(hand.Pressed);
    }

    private static void DashboardAndPermission()
    {
        TriggerCapture hand = default;
        hand.Update(true, false, true, false, 0, 0);
        hand.Update(true, false, true, true, 1, 5);
        Check.Equal(0, hand.Priority(false));
        hand.Update(true, true, true, true, 1, 10);
        Check.True(!hand.Captured && !hand.Pressed && !hand.Down);
        hand.Update(true, false, true, true, 1, 20);
        Check.True(!hand.Captured && !hand.Pressed);
        hand.Update(true, false, true, false, 0, 30);
        hand.Update(false, false, true, true, 1, 40);
        Check.True(hand.Pressed && !hand.Captured);
        hand.Update(true, false, true, true, 1, 50);
        Check.True(!hand.Pressed && !hand.Captured);
        hand.Update(false, false, true, false, 0, 60);
        hand.Update(false, false, true, true, 1, 70);
        Check.True(hand.Pressed && !hand.Captured);
    }

    private static void TrackingAndBindingLoss()
    {
        TriggerCapture hand = default;
        hand.Update(true, false, true, false, 0, 0);
        hand.Update(true, false, true, true, 1, 10);
        hand.Update(true, false, true, null, 0, 20);
        Check.True(hand.Captured && hand.Down && !hand.Pressed);
        hand.Update(true, false, true, true, 1, 31);
        Check.True(hand.Captured && !hand.Pressed);
        hand.Update(true, false, false, true, 1, 40, tracked: false);
        hand.Update(true, false, false, true, 1, 150, tracked: false);
        Check.True(!hand.Captured && !hand.Down);
        hand.Update(true, false, true, true, 1, 160);
        Check.True(!hand.Pressed && !hand.Captured);
        hand.Update(true, false, true, false, 0, 170);
        hand.Update(true, false, true, null, 0, 180);
        hand.Update(true, false, true, null, 0, 300);
        Check.True(!hand.Captured);
    }

    private static void HapticTiming()
    {
        KeyHaptics left = default, right = default;
        left.SetStrength(FeedbackLevel.Medium);
        right.SetStrength(FeedbackLevel.High);
        Check.Equal(0.55f, left.Amplitude);
        Check.Equal(0.85f, right.Amplitude);
        left.Schedule(100);
        right.Schedule(110);
        left.Schedule(125);
        Check.True(!left.TakeDue(125) && !right.TakeDue(125));
        Check.True(left.TakeDue(135) && !right.TakeDue(135));
        Check.True(right.TakeDue(145) && !left.TakeDue(145));
        Check.True(left.TakeDue(160) && !left.TakeDue(170) && !right.TakeDue(170));

        left.Schedule(200);
        right.Schedule(200);
        left.CancelPending();
        Check.True(!left.TakeDue(240) && right.TakeDue(240));
        left.Schedule(300);
        left.Schedule(500);
        Check.True(!left.TakeDue(510) && left.TakeDue(540) && !left.TakeDue(550));

        left.Schedule(600);
        left.SetStrength(FeedbackLevel.Off);
        Check.Equal(0f, left.Amplitude);
        left.Schedule(620);
        right.Schedule(620);
        left.SetStrength(FeedbackLevel.Low);
        Check.True(!left.TakeDue(660) && right.TakeDue(660));
        left.Schedule(680);
        Check.True(left.TakeDue(720));
        Check.Equal(0.25f, left.Amplitude);
    }
}
