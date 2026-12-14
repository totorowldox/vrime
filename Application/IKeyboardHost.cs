namespace Vrime;

/// <summary>What the keyboard can ask of the application and the state it needs to decide what is available.</summary>
internal interface IKeyboardHost
{
    int Caret { get; }
    int MessageLength { get; }
    bool IsComposing { get; }
    bool InSwitcher { get; }
    bool CanSend { get; }
    bool CanPaste { get; }
    /// <summary>Changes whenever the engine produces a new snapshot; candidate targets are bound to it.</summary>
    int SnapshotVersion { get; }

    void HandleKey(int keysym, int mask);
    bool Backspace();
    void OpenSwitcher();
    void ToggleAsciiMode();
    void CopyMessage();
    void PasteMessage();
    void SendMessage();
    void ClearMessage();
    void SelectCandidate(int index);
    void PlaceCaret(int index);
}
