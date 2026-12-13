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
}
