using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Vrime.Output;

internal sealed class KeySound : IDisposable
{
    private const uint Async = 1, NoDefault = 2, Memory = 4;
    private byte[] _wave;
    private int _volume;

    internal void SetVolume(FeedbackLevel level)
    {
        int volume = level switch
        {
            FeedbackLevel.Off => 0,
            FeedbackLevel.Low => 25,
            FeedbackLevel.Medium => 50,
            FeedbackLevel.High => 100,
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
        if (_volume == volume) return;
        // WinMM retains the memory for asynchronous playback. Stop before replacing it.
        if (_wave != null) PlaySound(null, 0, 0);
        _wave = volume == 0 ? null : CreateWave(volume);
        _volume = volume;
    }

    internal void Play()
    {
        if (_wave != null) PlaySound(_wave, 0, Async | Memory | NoDefault);
    }

    public void Dispose() => SetVolume(FeedbackLevel.Off);

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")]
    private static extern bool PlaySound(byte[] wave, nint module, uint flags);

    internal static byte[] CreateWave(int volume)
    {
        const int rate = 24000, samples = rate / 40, bytes = samples * sizeof(short);
        var wave = GC.AllocateArray<byte>(44 + bytes, pinned: true);
        using var writer = new BinaryWriter(new MemoryStream(wave));
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM, mono
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);

        // Short mechanical tap: a low body with a faster-decaying high transient.
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / rate;
            double body = Math.Sin(Math.Tau * 740 * t) * Math.Exp(-260 * t);
            double tick = Math.Sin(Math.Tau * 2180 * t) * Math.Exp(-550 * t);
            writer.Write((short)((body + 0.55 * tick) * volume * 155));
        }
        return wave;
    }
}
