using System;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using Vrime.Keyboard;
using Vrime.Output;
using Vrime.Rime;

namespace Vrime.Tests;

internal static class SessionTests
{
    internal static void Run()
    {
        SettingsRoundTrip();
        ClipboardAndDraft();
        HeldBackspace();
        SendAndRetry();
    }

    private static void SettingsRoundTrip()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "settings.json");
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(path, "{\"Language\":\"TraditionalChinese\",\"Port\":9001,\"Overlay\":{\"WidthCm\":80}}");
            var loaded = Settings.Load(path);
            Check.Equal(80, loaded.Overlay.WidthCm);
            Check.Equal(UiLanguage.TraditionalChinese, loaded.Language);
            Check.True(!loaded.CaptureTriggers);
            Check.Equal(FeedbackLevel.Off, loaded.KeySoundVolume);
            Check.Equal(FeedbackLevel.Medium, loaded.HapticStrength);
            var next = loaded with
            {
                Legends = KeyLegends.Zhuyin, Notify = false, Interval = 0.25f, CaptureTriggers = true,
                KeySoundVolume = FeedbackLevel.High, HapticStrength = FeedbackLevel.Off,
            };
            next.Save(path);
            Check.Equal(next, Settings.Load(path));
            File.WriteAllText(path, "{\"KeySoundVolume\":28,\"HapticStrength\":100}");
            next = Settings.Load(path);
            Check.Equal(FeedbackLevel.Low, next.KeySoundVolume);
            Check.Equal(FeedbackLevel.High, next.HapticStrength);
            next.Save(path);
            Check.Equal(next, Settings.Load(path));
            File.WriteAllText(path, "{\"KeySoundVolume\":0,\"HapticStrength\":55}");
            Check.Equal(FeedbackLevel.Off, Settings.Load(path).KeySoundVolume);
            Check.Equal(FeedbackLevel.Medium, Settings.Load(path).HapticStrength);
            File.WriteAllText(path, "{\"HapticStrength\":\"Unknown\"}");
            Check.Throws<JsonException>(() => Settings.Load(path));
            File.WriteAllText(path, "{");
            Check.Throws<JsonException>(() => Settings.Load(path));
            foreach (var json in new[] { "{\"Port\":65536}", "{\"Legends\":55}", "{\"Interval\":-1}", "{\"Overlay\":null}",
                         "{\"KeySoundVolume\":-1}", "{\"KeySoundVolume\":101}", "{\"HapticStrength\":-1}", "{\"HapticStrength\":101}" })
            {
                File.WriteAllText(path, json);
                Check.Throws<FormatException>(() => Settings.Load(path));
            }
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class Clipboard : IClipboard
    {
        public string Text = "";
        public int Reads;
        public bool TryRead(out string text) { Reads++; text = Text; return true; }
        public bool TryWrite(string text) { Text = text; return true; }
    }

    private static void ClipboardAndDraft()
    {
        using var engine = new RimeEngine();
        var clipboard = new Clipboard { Text = "a\r\nb\tc" };
        var session = new ChatSession(engine, clipboard);
        session.HandleKey('x', 0);
        session.PlaceCaret(0);
        session.PasteMessage();
        Check.Equal("a b cx", session.Message);
        Check.Equal(5, session.Caret);
        clipboard.Text = new string('y', ChatboxService.MaxLength - 5);
        session.PasteMessage();
        Check.Equal("a b cx", session.Message);
        Check.Equal(5, session.Caret);
        engine.Snapshot.IsComposing = true;
        session.PasteMessage();
        session.PlaceCaret(0);
        Check.Equal(2, clipboard.Reads);
        Check.Equal(5, session.Caret);
        session.CopyMessage();
        Check.Equal("a b cx", clipboard.Text);
        engine.Snapshot.IsComposing = false;
        engine.Snapshot.SchemaId = ".default";
        session.PasteMessage();
        Check.Equal(2, clipboard.Reads);
        session.SendMessage();
        Check.Equal("a b cx", session.Message);
    }

    private static void HeldBackspace()
    {
        using var engine = new RimeEngine();
        var session = new ChatSession(engine, new Clipboard { Text = "a\u0301bc" });
        long now = 0;
        var keyboard = new KeyboardInteraction(session, () => now);
        int clicks = 0;
        keyboard.KeyActivated += () => clicks++;
        keyboard.SetTargets(KeyboardGeometry.FixedTargets, false);
        var back = System.Linq.Enumerable.First(KeyboardGeometry.FixedTargets, t => t.Key?.Keysym == RimeKeys.BackSpace);
        var point = new System.Numerics.Vector2(back.Bounds.X + 5, back.Bounds.Y + 5);
        foreach (int pointer in new[] { 0, 1, 2 })
        {
            session.PasteMessage();
            clicks = 0;
            keyboard.MovePointer(pointer, point);
            Check.True(keyboard.Press(pointer));
            Check.Equal("a\u0301b", session.Message);
            now += KeyboardInteraction.RepeatDelayMs;
            Check.Equal<int?>(pointer, keyboard.RepeatBackspace());
            Check.Equal("a\u0301", session.Message);
            now += KeyboardInteraction.RepeatIntervalMs;
            Check.Equal<int?>(pointer, keyboard.RepeatBackspace());
            Check.Equal("", session.Message);
            now += KeyboardInteraction.RepeatIntervalMs;
            Check.True(keyboard.RepeatBackspace() == null);
            Check.Equal(3, clicks);
            keyboard.Release(pointer);
        }

        clicks = 0;
        engine.Snapshot.IsComposing = true;
        engine.Snapshot.Preedit = "ni";
        Check.True(!keyboard.Press(0));
        now += KeyboardInteraction.RepeatDelayMs;
        Check.True(keyboard.RepeatBackspace() == null);
        Check.Equal(0, clicks);
    }

    private sealed class Transport : IDatagramSender
    {
        internal bool Offline = true;
        internal int Sent;
        public void Send(ReadOnlySpan<byte> datagram)
        {
            if (Offline) throw new SocketException((int)SocketError.NetworkDown);
            Sent++;
        }
        public void Dispose() { }
    }

    private static void SendAndRetry()
    {
        double now = 0;
        using var engine = new RimeEngine();
        var transport = new Transport();
        using var chatbox = new ChatboxService(transport, 2, () => now);
        var session = new ChatSession(engine, new Clipboard());
        session.Configure(chatbox, true, KeyLegends.Auto);
        session.HandleKey('a', 0);
        session.HandleKey(RimeKeys.Return, 0);
        Check.Equal("a", session.Message);
        Check.True(!session.CanSend);
        transport.Offline = false;
        now += ChatboxService.RetryInterval;
        Check.True(session.CanSend);
        session.SendMessage();
        Check.Equal("", session.Message);
        Check.Equal(0, session.Caret);
        session.HandleKey('b', 0);
        session.HandleKey(RimeKeys.Return, 0);
        Check.Equal("b", session.Message);
        Check.Equal(1, transport.Sent);
    }
}
