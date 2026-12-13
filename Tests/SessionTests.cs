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
            var next = loaded with { Legends = KeyLegends.Zhuyin, Notify = false, Interval = 0.25f };
            next.Save(path);
            Check.Equal(next, Settings.Load(path));
            File.WriteAllText(path, "{");
            Check.Throws<JsonException>(() => Settings.Load(path));
            foreach (var json in new[] { "{\"Port\":65536}", "{\"Legends\":55}", "{\"Interval\":-1}", "{\"Overlay\":null}" })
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
