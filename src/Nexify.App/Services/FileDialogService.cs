using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Nexify.Core.Localization;
using Nexify.Core.Media;
using Nexify.Presentation;
using Serilog;

namespace Nexify.App.Services;

/// <summary>Open-file and folder dialogs (Microsoft.Win32, .NET 8) and Explorer/shell actions.</summary>
public sealed class FileDialogService(ILocalizationService loc, ILogger log) : IFileDialogService
{
    private string? _lastFolder;

    public IReadOnlyList<string> PickFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = loc["home.openFiles"],
            Multiselect = true,
            CheckFileExists = true,
            Filter = BuildFilter(),
        };
        if (_lastFolder is not null) dialog.InitialDirectory = _lastFolder;
        if (Show(dialog) != true) return [];

        _lastFolder = Path.GetDirectoryName(dialog.FileNames.FirstOrDefault());
        return dialog.FileNames;
    }

    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = loc["home.openFolder"], Multiselect = false };
        if (_lastFolder is not null) dialog.InitialDirectory = _lastFolder;
        if (Show(dialog) != true) return null;

        _lastFolder = dialog.FolderName;
        return dialog.FolderName;
    }

    public void OpenInExplorer(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            log.Error(ex, "Could not open {Path} in Explorer", path);
        }
    }

    public void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            // No application associated with the file type: fall back to Notepad (the notices are plain text).
            log.Warning(ex, "No default application for {Path}; opening it in Notepad", path);
            try
            {
                Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { path }, UseShellExecute = false })?.Dispose();
            }
            catch (Win32Exception inner)
            {
                log.Error(inner, "Could not open {Path}", path);
            }
        }
    }

    private static bool? Show(CommonDialog dialog) => Owner is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();

    private static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } w ? w : null;

    /// <summary>"All media", "Audio", "Video" and "All files", from <see cref="MediaFormats"/>.</summary>
    private string BuildFilter()
    {
        static string Patterns(IEnumerable<string> extensions) => string.Join(";", extensions.Order().Select(e => "*" + e));
        var audio = Patterns(MediaFormats.AudioExtensions);
        var video = Patterns(MediaFormats.VideoExtensions);
        return string.Join("|",
            $"{loc["dialog.allMedia"]}|{audio};{video}",
            $"{loc["dialog.audio"]}|{audio}",
            $"{loc["dialog.video"]}|{video}",
            $"{loc["dialog.allFiles"]}|*.*");
    }
}
