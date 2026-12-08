namespace Nexify.Presentation;

/// <summary>Windows file dialogs and shell actions (implemented in the app with Microsoft.Win32 and Explorer).</summary>
public interface IFileDialogService
{
    /// <summary>Multi-select "open files" dialog filtered on the media formats; empty when cancelled.</summary>
    IReadOnlyList<string> PickFiles();

    /// <summary>Folder picker; null when cancelled.</summary>
    string? PickFolder();

    /// <summary>Opens a folder in Explorer.</summary>
    void OpenInExplorer(string path);

    /// <summary>Opens a file with its default application.</summary>
    void OpenFile(string path);
}
