using Vrime.Output;
using Vrime.Rime;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Vrime;

[JsonConverter(typeof(JsonStringEnumConverter<UiLanguage>))]
internal enum UiLanguage { System, English, SimplifiedChinese, TraditionalChinese }

internal static class Ui
{
    internal static UiLanguage Language { get; private set; } = Resolve(CultureInfo.CurrentUICulture);

    internal static UiLanguage Resolve(CultureInfo culture)
    {
        // Windows exposes the script through the parent of regional Chinese cultures.
        for (; culture != CultureInfo.InvariantCulture; culture = culture.Parent)
        {
            switch (culture.Name)
            {
                case "zh-Hant": case "zh-CHT": case "zh-TW": case "zh-HK": case "zh-MO":
                    return UiLanguage.TraditionalChinese;
                case "zh-Hans": case "zh-CHS": case "zh":
                    return UiLanguage.SimplifiedChinese;
            }
        }
        return UiLanguage.English;
    }

    internal static void SetLanguage(UiLanguage preference) => Language = preference == UiLanguage.System
        ? Resolve(CultureInfo.CurrentUICulture) : preference;

    internal static string T(string english, string simplified, string traditional) => Language switch
    {
        UiLanguage.SimplifiedChinese => simplified,
        UiLanguage.TraditionalChinese => traditional,
        _ => english,
    };

    internal static string Settings => T("Settings", "设置", "設定");
    internal static string KeyboardWidth => T("Keyboard width", "键盘宽度", "鍵盤寬度");
    internal static string CursorDiameter => T("Cursor diameter", "光标直径", "游標直徑");

    internal static string EngineStatus(RimeEngine engine) => engine.Failure switch
    {
        RimeFailure.Deployment => T("Rime deployment failed; check the log directory.", "Rime 部署失败，请查看日志。", "Rime 部署失敗，請查看記錄檔。"),
        RimeFailure.Session => T("RimeCreateSession failed.", "无法创建 Rime 会话。", "無法建立 Rime 工作階段。"),
        _ => engine.Error ?? engine.LastNotification,
    };

    internal static string Notice(EditorNotice notice) => notice switch
    {
        EditorNotice.SwitcherUnavailable => T("Enable F4 or Ctrl+` in Rime’s switcher hotkeys.", "请在 Rime 方案选单快捷键中启用 F4 或 Ctrl+`。", "請在 Rime 方案選單快捷鍵中啟用 F4 或 Ctrl+`。"),
        EditorNotice.NothingToCopy => T("Nothing to copy", "没有可复制的内容", "沒有可複製的內容"),
        EditorNotice.Copied => T("Message copied", "已复制消息", "已複製訊息"),
        EditorNotice.ClipboardUnavailable => T("Clipboard unavailable; try again", "剪贴板不可用，请重试", "剪貼簿無法使用，請再試一次"),
        EditorNotice.FinishComposing => T("Finish composing first", "请先完成输入", "請先完成輸入"),
        EditorNotice.EmptyClipboard => T("No text on clipboard", "剪贴板中没有文本", "剪貼簿中沒有文字"),
        EditorNotice.PasteTooLong => string.Format(T("Paste would exceed {0} characters", "粘贴后将超过 {0} 个字符", "貼上後將超過 {0} 個字元"), ChatboxService.MaxLength),
        EditorNotice.Pasted => T("Text pasted", "已粘贴", "已貼上"),
        EditorNotice.TypingFailed => T("Could not send typing status", "无法发送输入状态", "無法傳送輸入狀態"),
        _ => "",
    };

    internal static string SendStatus(SendResult result, int length, string error) => result switch
    {
        SendResult.Disconnected => T("OSC disabled. Check Settings: ", "OSC 已停用，请检查设置：", "OSC 已停用，請檢查設定：") + error,
        SendResult.NetworkError => T("Network error. Message not sent.", "网络错误，消息未发送。", "網路錯誤，訊息未傳送。"),
        SendResult.TooLong => T("Too long: ", "消息过长：", "訊息過長：") + $"{length}/{ChatboxService.MaxLength}",
        SendResult.Throttled => T("Throttled, try again in a moment", "发送过快，请稍后重试", "傳送太快，請稍後再試"),
        SendResult.Sent => string.Format(T("Sent {0} chars", "已发送 {0} 个字符", "已傳送 {0} 個字元"), length),
        _ => "",
    };
}
