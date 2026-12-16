using Nexify.Core.Media;
using Nexify.Core.Queue;
using Xunit;

namespace Nexify.Presentation.Tests;

public sealed class HomeViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nexify-home-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRecentFiles _recent = new();
    private readonly FakeFileDialogs _dialogs = new();
    private readonly FakePlaybackEngine _engine = new();
    private readonly PlayQueue _queue = new(new Random(1));
    private readonly HomeViewModel _vm;

    public HomeViewModelTests()
    {
        var settings = new FakeSettingsService();
        var notifications = new RecordingNotifications();
        var player = new PlayerViewModel(_engine, _queue, settings, _recent, new FakeLocalization(), notifications, new SyncDispatcher());
        var opener = new MediaOpener(player, settings, notifications, new FakeLocalization(), (_, _) => { });
        _vm = new HomeViewModel(_recent, opener, _dialogs, new SyncDispatcher());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private static MediaItem Audio(string name) => new($@"C:\Music\{name}.mp3", MediaKind.Audio);

    [Fact]
    public void Home_RecentRefreshesOnChanged()
    {
        Assert.Empty(_vm.Recent);
        Assert.False(_vm.HasRecent);

        _recent.Add(Audio("a"));
        _recent.Add(Audio("b"));

        Assert.Equal([@"C:\Music\b.mp3", @"C:\Music\a.mp3"], _vm.Recent.Select(r => r.Path));
        Assert.True(_vm.HasRecent);

        _vm.RemoveRecentCommand.Execute(_vm.Recent[0]);
        Assert.Equal([@"C:\Music\b.mp3"], _recent.Removed);
        Assert.Equal(@"C:\Music\a.mp3", Assert.Single(_vm.Recent).Path);
    }

    [Fact]
    public void Home_ClearRecent_ClearsService()
    {
        _recent.Add(Audio("a"));

        _vm.ClearRecentCommand.Execute(null);

        Assert.Equal(1, _recent.ClearCalls);
        Assert.Empty(_vm.Recent);
        Assert.False(_vm.HasRecent);
    }

    [Fact]
    public async Task Home_OpenFiles_OpensPickedFiles_CancelDoesNothing()
    {
        await _vm.OpenFilesCommand.ExecuteAsync(null);
        Assert.Empty(_engine.Opened);

        _dialogs.FilesToPick = [@"C:\Music\x.mp3", @"C:\Music\y.mp3"];
        await _vm.OpenFilesCommand.ExecuteAsync(null);
        Assert.Equal([@"C:\Music\x.mp3", @"C:\Music\y.mp3"], _queue.Items.Select(i => i.Path));
    }

    [Fact]
    public async Task Home_PlayRecent_OpensThatFile()
    {
        _recent.Add(Audio("a"));
        await _vm.PlayRecentCommand.ExecuteAsync(_vm.Recent[0]);
        Assert.Equal(@"C:\Music\a.mp3", Assert.Single(_engine.Opened).Path);
    }

    [Fact]
    public void Home_RemoveRecent_RemovesOnlyThatFile()
    {
        _recent.Add(Audio("a"));
        _recent.Add(Audio("b"));
        _recent.Add(Audio("c"));

        _vm.RemoveRecentCommand.Execute(_vm.Recent[1]); // b

        Assert.Equal([@"C:\Music\b.mp3"], _recent.Removed);
        Assert.Equal([@"C:\Music\c.mp3", @"C:\Music\a.mp3"], _vm.Recent.Select(r => r.Path));
        Assert.True(_vm.HasRecent);
        Assert.Empty(_engine.Opened); // removing never plays
    }

    [Fact]
    public void Home_RemoveRecent_Null_DoesNothing()
    {
        _recent.Add(Audio("a"));

        _vm.RemoveRecentCommand.Execute(null);

        Assert.Empty(_recent.Removed);
        Assert.Single(_vm.Recent);
    }

    [Fact]
    public void Home_RemoveRecent_LastOne_HidesList()
    {
        _recent.Add(Audio("a"));

        _vm.RemoveRecentCommand.Execute(_vm.Recent[0]);

        Assert.Empty(_vm.Recent);
        Assert.False(_vm.HasRecent);
    }

    [Fact]
    public async Task Home_OpenFolder_OpensPickedFolderSorted()
    {
        var folder = Path.Combine(_root, "Album");
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "10 ten.mp3", "2 two.flac", "1 one.mp3", "cover.jpg" })
            File.WriteAllText(Path.Combine(folder, name), string.Empty);
        _dialogs.FolderToPick = folder;

        await _vm.OpenFolderCommand.ExecuteAsync(null);

        Assert.Equal(["1 one.mp3", "2 two.flac", "10 ten.mp3"], _queue.Items.Select(i => Path.GetFileName(i.Path)));
        Assert.Equal("1 one.mp3", Path.GetFileName(Assert.Single(_engine.Opened).Path));
    }

    [Fact]
    public async Task Home_OpenFolder_Cancelled_DoesNothing()
    {
        _dialogs.FolderToPick = null;
        await _vm.OpenFolderCommand.ExecuteAsync(null);

        _dialogs.FolderToPick = string.Empty;
        await _vm.OpenFolderCommand.ExecuteAsync(null);

        Assert.Empty(_queue.Items);
        Assert.Empty(_engine.Opened);
    }
}
