using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using Vrime.Output;

namespace Vrime.Tests
{
    internal static class ChatboxTests
    {
        internal static void Run()
        {
            InputWireFormat();
            InputWireFormatPadding();
            InputWireFormatMaxLengthFitsExactly();
            TypingWireFormat();
            EncodersWriteIntoOversizedBuffers();
            ValidationNeverTouchesNetwork();
            ThrottleBoundaries();
            ThrottleFollowsIntervalChanges();
            SendFailureKeepsThrottleFreeAndBacksOff();
            TypingOnlyTransmitsChanges();
            TypingFailureDoesNotUpdateCache();
            TypingFailureSuppressesFrameRetries();
            DisposeClearsTypingBestEffort();
            DisposedServiceReportsDisconnected();
            NonSocketErrorsPropagate();
        }

        private sealed class FakeSender : IDatagramSender
        {
            public readonly List<byte[]> Datagrams = new List<byte[]>();
            public int Attempts;
            public int Disposals;
            public bool Fail;
            public Exception FailWith;

            public void Send(ReadOnlySpan<byte> datagram)
            {
                Attempts++;
                if (FailWith != null) throw FailWith;
                if (Fail) throw new SocketException((int)SocketError.ConnectionReset);
                Datagrams.Add(datagram.ToArray());
            }

            public void Dispose() => Disposals++;
        }

        private sealed class Clock
        {
            public double Now = 100;
            public double Read() => Now;
        }

        private static (ChatboxService service, FakeSender sender, Clock clock) Create(float interval = 1.5f)
        {
            var sender = new FakeSender();
            var clock = new Clock();
            return (new ChatboxService(sender, interval, clock.Read), sender, clock);
        }

        // ASCII-only datagrams compare as readable strings with \0 padding.
        private static string Ascii(byte[] datagram) => Encoding.Latin1.GetString(datagram);

        private static string Hex(byte[] datagram, int from = 0) => Convert.ToHexString(datagram, from, datagram.Length - from);

        private static byte[] Encode(string text, bool notify)
        {
            var buffer = new byte[OscChatbox.GetInputLength(text)];
            Check.Equal(buffer.Length, OscChatbox.WriteInput(buffer, text, notify));
            return buffer;
        }

        private static void InputWireFormat()
        {
            Check.Equal("/chatbox/input\0\0,sTT\0\0\0\0hi\0\0", Ascii(Encode("hi", true)));
            Check.Equal("/chatbox/input\0\0,sTF\0\0\0\0hi\0\0", Ascii(Encode("hi", false)));
        }

        private static void InputWireFormatPadding()
        {
            // A string whose length is already a multiple of 4 still gets four NULs.
            Check.Equal("/chatbox/input\0\0,sTT\0\0\0\0abcd\0\0\0\0", Ascii(Encode("abcd", true)));
            Check.Equal("/chatbox/input\0\0,sTT\0\0\0\0abc\0", Ascii(Encode("abc", true)));
            Check.Equal("/chatbox/input\0\0,sTT\0\0\0\0\0\0\0\0", Ascii(Encode("", true)));
            // UTF-8: 6 bytes -> 2 NULs; 4-byte surrogate pair -> 4 NULs; 3 bytes -> 1 NUL.
            Check.Equal("E4BDA0E5A5BD0000", Hex(Encode("\u4f60\u597d", true), OscChatbox.InputHeaderLength));
            Check.Equal("F09F988000000000", Hex(Encode("\U0001F600", true), OscChatbox.InputHeaderLength));
            Check.Equal("E4BDA000", Hex(Encode("\u4f60", true), OscChatbox.InputHeaderLength));
        }

        private static void InputWireFormatMaxLengthFitsExactly()
        {
            // 144 chars of 3-byte UTF-8 is the largest legal payload: 432 bytes + 4 NULs after the 24-byte header.
            var text = new string('\u4f60', ChatboxService.MaxLength);
            var (service, sender, _) = Create();
            Check.Equal(SendResult.Sent, service.Send(text, true));
            Check.Equal(OscChatbox.InputHeaderLength + 432 + 4, sender.Datagrams[0].Length);
            Check.Equal("00000000", Hex(sender.Datagrams[0], sender.Datagrams[0].Length - 4));
        }

        private static void TypingWireFormat()
        {
            var buffer = new byte[OscChatbox.TypingLength];
            Check.Equal(OscChatbox.TypingLength, OscChatbox.WriteTyping(buffer, true));
            Check.Equal("/chatbox/typing\0,T\0\0", Ascii(buffer));
            Check.Equal(OscChatbox.TypingLength, OscChatbox.WriteTyping(buffer, false));
            Check.Equal("/chatbox/typing\0,F\0\0", Ascii(buffer));
        }

        private static void EncodersWriteIntoOversizedBuffers()
        {
            // Stale bytes after the datagram must not leak into it and padding must be written even over dirty memory.
            var dirty = new byte[64];
            Array.Fill(dirty, (byte)0xFF);
            var written = OscChatbox.WriteInput(dirty, "abc", true);
            Check.Equal("/chatbox/input\0\0,sTT\0\0\0\0abc\0", Ascii(dirty[..written]));
            Check.Equal("FFFF", Hex(dirty[written..(written + 2)]));

            Array.Fill(dirty, (byte)0xFF);
            written = OscChatbox.WriteTyping(dirty, false);
            Check.Equal("/chatbox/typing\0,F\0\0", Ascii(dirty[..written]));
        }

        private static void ValidationNeverTouchesNetwork()
        {
            var (service, sender, _) = Create();
            Check.Equal(SendResult.Empty, service.Availability(0));
            Check.Equal(SendResult.Empty, service.Availability(-1));
            Check.Equal(SendResult.Ready, service.Availability(1));
            Check.Equal(SendResult.Ready, service.Availability(ChatboxService.MaxLength));
            Check.Equal(SendResult.TooLong, service.Availability(ChatboxService.MaxLength + 1));

            Check.Equal(SendResult.Empty, service.Send(null, true));
            Check.Equal(SendResult.Empty, service.Send("", true));
            Check.Equal(SendResult.TooLong, service.Send(new string('x', ChatboxService.MaxLength + 1), true));
            Check.Equal(0, sender.Attempts);

            // Rejected messages must not start the throttle.
            Check.Equal(SendResult.Sent, service.Send("ok", true));
        }

        private static void ThrottleBoundaries()
        {
            var (service, sender, clock) = Create(1.5f);
            Check.Equal(SendResult.Sent, service.Send("a", true));
            Check.Equal(SendResult.Throttled, service.Availability(1));
            Check.Equal(SendResult.Throttled, service.Send("b", true));
            Check.Equal(1, sender.Attempts);

            clock.Now = 101.4;
            Check.Equal(SendResult.Throttled, service.Send("b", true));
            clock.Now = 101.5; // exactly the interval
            Check.Equal(SendResult.Ready, service.Availability(1));
            Check.Equal(SendResult.Sent, service.Send("b", false));
            Check.Equal(2, sender.Datagrams.Count);

            // Validation wins over throttling so the UI can report a fixable problem.
            Check.Equal(SendResult.Empty, service.Availability(0));
            Check.Equal(SendResult.TooLong, service.Availability(ChatboxService.MaxLength + 1));

            // A NaN interval must not lock sending forever.
            service.MinSendInterval = float.NaN;
            Check.Equal(SendResult.Ready, service.Availability(1));
        }

        private static void ThrottleFollowsIntervalChanges()
        {
            var (service, _, clock) = Create(1f);
            Check.Equal(SendResult.Sent, service.Send("a", true));
            clock.Now += 1;
            Check.Equal(SendResult.Ready, service.Availability(1));
            service.MinSendInterval = 3f;
            Check.Equal(SendResult.Throttled, service.Availability(1));
            service.MinSendInterval = 0f;
            Check.Equal(SendResult.Ready, service.Availability(1));
        }

        private static void SendFailureKeepsThrottleFreeAndBacksOff()
        {
            var (service, sender, clock) = Create(5f);
            Check.Equal(SendResult.Sent, service.Send("first", true));
            clock.Now += 5;

            sender.Fail = true;
            Check.Equal(SendResult.NetworkError, service.Send("draft", true));
            Check.Equal(2, sender.Attempts);

            // Repeated frames within the back-off neither retry nor change the verdict.
            for (var i = 0; i < 50; i++)
            {
                clock.Now += 0.01;
                Check.Equal(SendResult.NetworkError, service.Availability(5));
                Check.Equal(SendResult.NetworkError, service.Send("draft", true));
            }
            Check.Equal(2, sender.Attempts);

            // Validation still reports user-fixable problems during the back-off.
            Check.Equal(SendResult.Empty, service.Availability(0));
            Check.Equal(SendResult.TooLong, service.Send(new string('x', ChatboxService.MaxLength + 1), true));

            // After the back-off exactly one retry happens; a still-failing network backs off again.
            clock.Now += ChatboxService.RetryInterval;
            Check.Equal(SendResult.Ready, service.Availability(5));
            Check.Equal(SendResult.NetworkError, service.Send("draft", true));
            Check.Equal(3, sender.Attempts);
            Check.Equal(SendResult.NetworkError, service.Send("draft", true));
            Check.Equal(3, sender.Attempts);

            // Recovery: the failed attempts never started the throttle, so the draft goes out immediately.
            sender.Fail = false;
            clock.Now += ChatboxService.RetryInterval;
            Check.Equal(SendResult.Sent, service.Send("draft", true));
            Check.Equal("draft", Ascii(sender.Datagrams[1])[OscChatbox.InputHeaderLength..^3]);
            Check.Equal(SendResult.Throttled, service.Send("next", true));
        }

        private static void TypingOnlyTransmitsChanges()
        {
            var (service, sender, _) = Create();
            Check.True(service.SetTyping(true));
            Check.True(service.SetTyping(true));
            Check.Equal(1, sender.Datagrams.Count);
            Check.Equal("/chatbox/typing\0,T\0\0", Ascii(sender.Datagrams[0]));
            Check.True(service.SetTyping(false));
            Check.True(service.SetTyping(false));
            Check.Equal(2, sender.Datagrams.Count);
            Check.Equal("/chatbox/typing\0,F\0\0", Ascii(sender.Datagrams[1]));

            // The very first state is always transmitted, even when false.
            var (fresh, freshSender, _) = Create();
            Check.True(fresh.SetTyping(false));
            Check.Equal(1, freshSender.Datagrams.Count);
        }

        private static void TypingFailureDoesNotUpdateCache()
        {
            var (service, sender, clock) = Create();
            sender.Fail = true;
            Check.True(!service.SetTyping(true));

            sender.Fail = false;
            clock.Now += ChatboxService.RetryInterval;
            Check.True(service.SetTyping(true));
            Check.Equal(1, sender.Datagrams.Count);
            Check.Equal("/chatbox/typing\0,T\0\0", Ascii(sender.Datagrams[0]));

            // A failed "stopped typing" must leave the bubble marked as shown, so it is retried.
            sender.Fail = true;
            Check.True(!service.SetTyping(false));
            sender.Fail = false;
            clock.Now += ChatboxService.RetryInterval;
            Check.True(service.SetTyping(false));
            Check.Equal("/chatbox/typing\0,F\0\0", Ascii(sender.Datagrams[1]));
        }

        private static void TypingFailureSuppressesFrameRetries()
        {
            var (service, sender, clock) = Create();
            sender.Fail = true;
            Check.True(!service.SetTyping(true));
            for (var i = 0; i < 50; i++)
            {
                clock.Now += 0.01;
                Check.True(!service.SetTyping(true));
            }
            Check.Equal(1, sender.Attempts);

            // The shared back-off also holds off chat sends, and a chat failure holds off typing.
            Check.Equal(SendResult.NetworkError, service.Send("x", true));
            Check.Equal(1, sender.Attempts);

            clock.Now += ChatboxService.RetryInterval;
            Check.Equal(SendResult.NetworkError, service.Send("x", true));
            Check.True(!service.SetTyping(true));
            Check.Equal(2, sender.Attempts);
        }

        private static void DisposeClearsTypingBestEffort()
        {
            var (shown, shownSender, _) = Create();
            shown.SetTyping(true);
            shown.Dispose();
            Check.Equal(2, shownSender.Datagrams.Count);
            Check.Equal("/chatbox/typing\0,F\0\0", Ascii(shownSender.Datagrams[1]));
            Check.Equal(1, shownSender.Disposals);

            var (hidden, hiddenSender, _) = Create();
            hidden.SetTyping(true);
            hidden.SetTyping(false);
            hidden.Dispose();
            Check.Equal(2, hiddenSender.Datagrams.Count);

            var (untouched, untouchedSender, _) = Create();
            untouched.Dispose();
            Check.Equal(0, untouchedSender.Attempts);

            // A dead socket must not make Dispose throw, and the socket is still released.
            var (broken, brokenSender, _) = Create();
            broken.SetTyping(true);
            brokenSender.Fail = true;
            broken.Dispose();
            Check.Equal(1, brokenSender.Disposals);
        }

        private static void DisposedServiceReportsDisconnected()
        {
            var (service, sender, _) = Create();
            service.Dispose();
            service.Dispose();
            Check.Equal(1, sender.Disposals);
            Check.Equal(SendResult.Disconnected, service.Availability(1));
            Check.Equal(SendResult.Disconnected, service.Send("x", true));
            Check.True(!service.SetTyping(true));
            Check.Equal(0, sender.Attempts);
        }

        private static void NonSocketErrorsPropagate()
        {
            // Only SocketException is a recoverable network condition; bugs must not be swallowed as one.
            var (service, sender, _) = Create();
            sender.FailWith = new InvalidOperationException();
            Check.Throws<InvalidOperationException>(() => service.Send("x", true));
            Check.Throws<InvalidOperationException>(() => service.SetTyping(true));
        }
    }
}
