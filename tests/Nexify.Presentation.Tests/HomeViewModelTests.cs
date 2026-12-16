using Nexify.Core.Media;
using Nexify.Core.Queue;
using Nexify.Core.Recent;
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
        _vm = new HomeViewModel(_recent, opener, _dialogs, new SyncDispatcher(), Inline);
        _opener = opener;
    }

    private readonly MediaOpener _opener;

    /// <summary>Runs the disk check inline so the other tests stay synchronous.</summary>
    private static Task<IReadOnlyList<RecentFile>> Inline(Func<IReadOnlyList<RecentFile>> work) => Task.FromResult(work());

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

    [Fact]
    public async Task Home_RecentCheck_RunsOffTheCallingThread_AndIsAppliedViaDispatcher()
    {
        var recent = new BlockingRecentFiles();
        recent.Items.Add(new RecentFile(@"C:\Music\a.mp3", MediaKind.Audio, DateTimeOffset.UtcNow));
        var dispatcher = new DeferredDispatcher { Deferring = true };

        var ctor = Task.Run(() => new HomeViewModel(recent, _opener, _dialogs, dispatcher));
        // The constructor must not wait for the (slow) existence check.
        Assert.Same(ctor, await Task.WhenAny(ctor, Task.Delay(TimeSpan.FromSeconds(5))));
        var vm = await ctor;
        Assert.Empty(vm.Recent);

        recent.Release.Set();
        Assert.True(await WaitUntil(() => dispatcher.PendingCount > 0));
        Assert.Empty(vm.Recent); // nothing touched outside the dispatcher
        dispatcher.Flush();

        Assert.Equal(@"C:\Music\a.mp3", Assert.Single(vm.Recent).Path);
        Assert.True(vm.HasRecent);
    }

    [Fact]
    public async Task Home_RecentCheck_StaleResultNeverOverwritesNewer()
    {
        var pending = new List<TaskCompletionSource<IReadOnlyList<RecentFile>>>();
        Task<IReadOnlyList<RecentFile>> Manual(Func<IReadOnlyList<RecentFile>> _)
        {
            var tcs = new TaskCompletionSource<IReadOnlyList<RecentFile>>();
            pending.Add(tcs);
            return tcs.Task;
        }
        var recent = new FakeRecentFiles();
        var dispatcher = new DeferredDispatcher();
        var vm = new HomeViewModel(recent, _opener, _dialogs, dispatcher, Manual);
        recent.Add(Audio("a"));
        Assert.Equal(2, pending.Count);

        // Both results arrive (newest first), then the UI queue runs.
        dispatcher.Deferring = true;
        var newer = new RecentFile(@"C:\Music\a.mp3", MediaKind.Audio, DateTimeOffset.UtcNow);
        pending[1].SetResult([newer]);
        pending[0].SetResult([]);
        Assert.True(await WaitUntil(() => dispatcher.PendingCount == 2));
        dispatcher.Flush();

        Assert.Equal(@"C:\Music\a.mp3", Assert.Single(vm.Recent).Path);
        Assert.True(vm.HasRecent);
    }

    [Fact]
    public void Home_RecentCheck_Failure_KeepsPreviousList()
    {
        var fail = false;
        Task<IReadOnlyList<RecentFile>> Runner(Func<IReadOnlyList<RecentFile>> work)
            => fail ? Task.FromException<IReadOnlyList<RecentFile>>(new IOException("offline")) : Task.FromResult(work());
        var recent = new FakeRecentFiles();
        var vm = new HomeViewModel(recent, _opener, _dialogs, new SyncDispatcher(), Runner);
        recent.Add(Audio("a"));
        fail = true;
        recent.Add(Audio("b"));
        Assert.Equal(@"C:\Music\a.mp3", Assert.Single(vm.Recent).Path);
    }

    private static async Task<bool> WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 500; i++)
        {
            if (condition()) return true;
            await Task.Delay(10);
        }
        return condition();
    }

    private sealed class BlockingRecentFiles : IRecentFilesService
    {
        public List<RecentFile> Items { get; } = [];
        public ManualResetEventSlim Release { get; } = new();
        public bool LoadedFromCorruptFile => false;
        public void Load() { }
        public IReadOnlyList<RecentFile> GetVisible()
        {
            Release.Wait(TimeSpan.FromSeconds(10));
            return [.. Items];
        }
        public void Add(MediaItem item) { }
        public void Remove(string path) { }
        public void Clear() { }
        public event EventHandler? Changed { add { } remove { } }
    }
}
