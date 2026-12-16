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
    private readonly Func<Func<IReadOnlyList<RecentFile>>, Task<IReadOnlyList<RecentFile>>> _runInBackground;
    private int _refreshSeq;

    /// <param name="runInBackground">
    /// Runs the existence check of the recent files (File.Exists can block for seconds on an offline
    /// network share). Defaults to <see cref="Task.Run{TResult}(Func{TResult})"/>; tests pass an inline runner.
    /// </param>
    public HomeViewModel(IRecentFilesService recent, MediaOpener opener, IFileDialogService dialogs, IUiDispatcher dispatcher,
        Func<Func<IReadOnlyList<RecentFile>>, Task<IReadOnlyList<RecentFile>>>? runInBackground = null)
    {
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));
        Opener = opener ?? throw new ArgumentNullException(nameof(opener));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _runInBackground = runInBackground ?? (work => Task.Run(work));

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

    /// <summary>
    /// Starts an existence check off the UI thread and applies the result through the dispatcher.
    /// A sequence number makes sure a slow, older check never overwrites the result of a newer one.
    /// </summary>
    private void Refresh()
    {
        var seq = Interlocked.Increment(ref _refreshSeq);
        _ = RefreshAsync(seq);
    }

    private async Task RefreshAsync(int seq)
    {
        IReadOnlyList<RecentFile> visible;
        try
        {
            visible = await _runInBackground(_recent.GetVisible).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return; // keep the list that is shown; the next change triggers a new check
        }
        _dispatcher.Post(() =>
        {
            if (seq != Volatile.Read(ref _refreshSeq)) return;
            Recent.Clear();
            foreach (var file in visible) Recent.Add(file);
            HasRecent = Recent.Count > 0;
        });
    }
}
