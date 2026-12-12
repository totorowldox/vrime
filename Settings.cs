using System;
using System.IO;
using System.Text.Json;

namespace Vrime;

internal sealed record Placement
{
    public int WidthCm { get; init; } = 75;
    public int DistanceCm { get; init; } = 70;
    public int DropCm { get; init; } = 30;
    public int TiltDegrees { get; init; } = 30;
    public int CursorMm { get; init; } = 15;
}

internal sealed record Settings
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 9000;
    public bool Notify { get; init; } = true;
    public float Interval { get; init; } = 1.5f;
    public Placement Overlay { get; init; } = new();

    internal static readonly string DirectoryPath = Path.Combine(
        Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData", "LocalLow", "DefaultCompany", "vrime");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    internal void Validate()
    {
        if (Uri.CheckHostName(Host) == UriHostNameType.Unknown)
            throw new FormatException("Enter an OSC host name or IP address without a port.");
        if (Port is < 1 or > 65535) throw new FormatException("Port must be between 1 and 65535.");
        if (!float.IsFinite(Interval) || Interval is < 0 or > 60)
            throw new FormatException("Send interval must be between 0 and 60 seconds.");
        if (Overlay is not { WidthCm: >= 30 and <= 200, DistanceCm: >= 20 and <= 200,
            DropCm: >= 0 and <= 100, TiltDegrees: >= 0 and <= 90, CursorMm: >= 3 and <= 50 })
            throw new FormatException("Overlay placement is outside the supported range.");
    }

    internal static Settings Load()
    {
        if (!File.Exists(FilePath)) return new();
        var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? throw new JsonException("Empty settings.");
        settings.Validate();
        return settings;
    }

    internal void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FilePath, true);
    }
}
