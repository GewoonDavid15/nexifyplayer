using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nexify.Core.Recent;

namespace Nexify.Presentation;

/// <summary>Home (spec 3.1): open files or a folder, drop zone and the "recently opened" list.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly IRecentFilesService _recent;
    private readonly IFileDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;

    public HomeViewModel(IRecentFilesService recent, MediaOpener opener, IFileDialogService dialogs, IUiDispatcher dispatcher)
    {
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));
        Opener = opener ?? throw new ArgumentNullException(nameof(opener));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        OpenFilesCommand = new AsyncRelayCommand(OpenFilesAsync);
        OpenFolderCommand = new AsyncRelayCommand(OpenFolderAsync);
        PlayRecentCommand = new AsyncRelayCommand<RecentFile>(PlayRecentAsync);
        RemoveRecentCommand = new RelayCommand<RecentFile>(r =>
        {
            if (r is not null) _recent.Remove(r.Path);
        });
        ClearRecentCommand = new RelayCommand(_recent.Clear);

        _recent.Changed += (_, _) => _dispatcher.Post(Refresh);
        Refresh();
    }

    /// <summary>Opens the paths (and exposes <see cref="MediaOpener.IsBusy"/> for the loading indicator).</summary>
    public MediaOpener Opener { get; }

    /// <summary>Newest first, at most 20, without files that no longer exist.</summary>
    public ObservableCollection<RecentFile> Recent { get; } = [];

    [ObservableProperty]
    private bool _hasRecent;

    public AsyncRelayCommand OpenFilesCommand { get; }
    public AsyncRelayCommand OpenFolderCommand { get; }
    public AsyncRelayCommand<RecentFile> PlayRecentCommand { get; }
    public RelayCommand<RecentFile> RemoveRecentCommand { get; }
    public RelayCommand ClearRecentCommand { get; }

    private Task OpenFilesAsync()
    {
        var files = _dialogs.PickFiles();
        return files.Count == 0 ? Task.CompletedTask : Opener.OpenPathsAsync(files);
    }

    private Task OpenFolderAsync()
        => _dialogs.PickFolder() is { Length: > 0 } folder ? Opener.OpenPathsAsync([folder]) : Task.CompletedTask;

    private Task PlayRecentAsync(RecentFile? file)
        => file is null ? Task.CompletedTask : Opener.OpenPathsAsync([file.Path]);

    private void Refresh()
    {
        var visible = _recent.GetVisible();
        Recent.Clear();
        foreach (var file in visible) Recent.Add(file);
        HasRecent = Recent.Count > 0;
    }
}
