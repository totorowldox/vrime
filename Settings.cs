using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vrime;

[JsonConverter(typeof(FeedbackLevelConverter))]
internal enum FeedbackLevel { Off, Low, Medium, High }

internal sealed class FeedbackLevelConverter : JsonConverter<FeedbackLevel>
{
    public override FeedbackLevel Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        // Older settings stored slider percentages. Only an explicit zero should mute feedback.
        if (reader.TokenType == JsonTokenType.Number)
        {
            int percent = reader.GetInt32();
            return percent switch
            {
                0 => FeedbackLevel.Off,
                >= 1 and < 40 => FeedbackLevel.Low,
                >= 40 and <= 70 => FeedbackLevel.Medium,
                > 70 and <= 100 => FeedbackLevel.High,
                _ => throw new FormatException(Ui.T("Invalid feedback level.", "反馈强度无效。", "回饋強度無效。")),
            };
        }
        if (reader.TokenType == JsonTokenType.String && Enum.TryParse<FeedbackLevel>(reader.GetString(), true, out var level)
            && Enum.IsDefined(level)) return level;
        throw new JsonException(Ui.T("Invalid feedback level.", "反馈强度无效。", "回饋強度無效。"));
    }

    public override void Write(Utf8JsonWriter writer, FeedbackLevel value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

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
    public UiLanguage Language { get; init; }
    public Keyboard.KeyLegends Legends { get; init; }
    public FeedbackLevel KeySoundVolume { get; init; }
    public FeedbackLevel HapticStrength { get; init; } = FeedbackLevel.Medium;
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 9000;
    public bool Notify { get; init; } = true;
    public bool CaptureTriggers { get; init; }
    public float Interval { get; init; } = 1.5f;
    public Placement Overlay { get; init; } = new();

    internal static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "vrime");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    internal void Validate()
    {
        if (!Enum.IsDefined(Language)) throw new FormatException(Ui.T("Invalid language.", "语言无效。", "語言無效。"));
        if (!Enum.IsDefined(Legends)) throw new FormatException(Ui.T("Invalid key labels.", "按键标注无效。", "按鍵標示無效。"));
        if (Uri.CheckHostName(Host) == UriHostNameType.Unknown)
            throw new FormatException(Ui.T("Enter an OSC host name or IP address without a port.", "请输入 OSC 主机名或 IP 地址，不要包含端口。", "請輸入 OSC 主機名稱或 IP 位址，不要包含連接埠。"));
        if (Port is < 1 or > 65535) throw new FormatException(Ui.T("Port must be between 1 and 65535.", "端口必须在 1 到 65535 之间。", "連接埠必須介於 1 到 65535。"));
        if (!float.IsFinite(Interval) || Interval is < 0 or > 60)
            throw new FormatException(Ui.T("Send interval must be between 0 and 60 seconds.", "发送间隔必须在 0 到 60 秒之间。", "傳送間隔必須介於 0 到 60 秒。"));
        if (Overlay is not { WidthCm: >= 30 and <= 200, DistanceCm: >= 20 and <= 200,
            DropCm: >= 0 and <= 100, TiltDegrees: >= 0 and <= 90, CursorMm: >= 3 and <= 50 })
            throw new FormatException(Ui.T("Overlay placement is outside the supported range.", "键盘位置或尺寸超出范围。", "鍵盤位置或尺寸超出範圍。"));
    }

    internal static Settings Load() => Load(FilePath);

    internal static Settings Load(string path)
    {
        if (!File.Exists(path)) return new();
        var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? throw new JsonException(Ui.T("Empty settings.", "设置为空。", "設定為空。"));
        settings.Validate();
        return settings;
    }

    internal void Save() => Save(FilePath);

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, path, true);
    }
}
