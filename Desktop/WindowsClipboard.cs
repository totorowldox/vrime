using System.Runtime.InteropServices;
using System.Windows;

namespace Vrime;

internal sealed class WindowsClipboard : IClipboard
{
    public bool TryWrite(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch (ExternalException) { return false; }
    }

    public bool TryRead(out string text)
    {
        try { text = Clipboard.GetText(); return true; }
        catch (ExternalException) { text = null; return false; }
    }
}
