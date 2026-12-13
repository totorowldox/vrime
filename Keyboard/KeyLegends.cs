using System.Text.Json.Serialization;
using Vrime.Rime;

namespace Vrime.Keyboard;

[JsonConverter(typeof(JsonStringEnumConverter<KeyLegends>))]
internal enum KeyLegends { Auto, Latin, Zhuyin, Cangjie }

internal static class LegendMap
{
    internal static KeyLegends Resolve(KeyLegends preference, RimeSnapshot snapshot)
    {
        if (snapshot.IsAsciiMode || snapshot.InSwitcher) return KeyLegends.Latin;
        if (preference != KeyLegends.Auto) return preference;
        return snapshot.SchemaId switch
        {
            "bopomofo" or "bopomofo_tw" or "bopomofo_express" => KeyLegends.Zhuyin,
            "cangjie" or "cangjie3" or "cangjie5" or "cangjie5_express" or
                "quick" or "quick3" or "quick5" => KeyLegends.Cangjie,
            _ => KeyLegends.Latin,
        };
    }

    // Display only: the engine still receives the original ASCII key and modifiers.
    internal static char Symbol(KeyLegends profile, char key)
    {
        if (profile == KeyLegends.Cangjie && key is >= 'a' and <= 'z')
            return "日月金木水火土竹戈十大中一弓人心手口尸廿山女田難卜符"[key - 'a'];
        if (profile == KeyLegends.Zhuyin)
        {
            int index = "1qaz2wsxedcrfv5tgbyhnujm8ik,9ol.0p;/- 6347".IndexOf(key);
            if (index >= 0) return "ㄅㄆㄇㄈㄉㄊㄋㄌㄍㄎㄏㄐㄑㄒㄓㄔㄕㄖㄗㄘㄙㄧㄨㄩㄚㄛㄜㄝㄞㄟㄠㄡㄢㄣㄤㄥㄦˉˊˇˋ˙"[index];
        }
        return '\0';
    }
}
