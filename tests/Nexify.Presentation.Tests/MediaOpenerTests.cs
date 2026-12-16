using Nexify.Core.Media;
using Nexify.Core.Queue;
using Nexify.Core.Settings;
using Xunit;

namespace Nexify.Presentation.Tests;

public sealed class MediaOpenerTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nexify-opener-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlaybackEngine _engine = new();
    private readonly PlayQueue _queue = new(new Random(1));
    private readonly FakeSettingsService _settings = new();
    private readonly RecordingNotifications _notifications = new();
    private readonly List<(Exception Error, int Count)> _logged = [];
    private PlayerViewModel _player;

    public MediaOpenerTests()
    {
        Directory.CreateDirectory(_root);
        _player = CreatePlayer();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private PlayerViewModel CreatePlayer()
        => new(_engine, _queue, _settings, new FakeRecentFiles(), new FakeLocalization(), _notifications, new SyncDispatcher());

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private void LogFailure(Exception error, int count) => _logged.Add((error, count));

    private MediaOpener Create() => new(_player, _settings, _notifications, new FakeLocalization(), LogFailure);

    private MediaOpener Create(Func<IEnumerable<string>, CancellationToken, Task<ScanResult>> classify)
        => new(_player, _settings, _notifications, new FakeLocalization(), LogFailure, classify);

    private static ScanResult Found(params string[] paths)
        => new([.. paths.Select(p => new MediaItem(p, MediaKind.Audio))], 0, []);

    [Fact]
    public async Task OpenPaths_ReplaceBehavior_ReplacesQueue()
    {
        _queue.AddRange([new MediaItem(Touch("old.mp3"), MediaKind.Audio)]);
        var a = Touch("album", "1 a.mp3");
        var b = Touch("album", "2 b.flac");

        await Create().OpenPathsAsync([Path.Combine(_root, "album")]);

        Assert.Equal([a, b], _queue.Items.Select(i => i.Path));
        Assert.Equal(a, Assert.Single(_engine.Opened).Path);
    }

    [Fact]
    public async Task OpenPaths_AppendBehavior_Appends()
    {
        var old = Touch("old.mp3");
        _settings.Update(s => s with { OpenBehavior = OpenBehavior.Append });
        await _player.PlayItemsAsync([new MediaItem(old, MediaKind.Audio)], OpenBehavior.Replace);
        _engine.RaiseState(Core.Playback.PlaybackState.Playing);
        var video = Touch("clip.mp4");

        await Create().OpenPathsAsync([video]);

        Assert.Equal([old, video], _queue.Items.Select(i => i.Path));
        Assert.Equal(old, Assert.Single(_engine.Opened).Path); // playback is not interrupted
    }

    [Fact]
    public async Task OpenPaths_Unsupported_ShowsSkippedCount()
    {
        var song = Touch("song.mp3");
        var doc = Touch("notes.txt");
        var img = Touch("cover.jpg");

        await Create().OpenPathsAsync([song, doc, img]);

        var (message, kind) = Assert.Single(_notifications.Shown);
        Assert.StartsWith("error.skippedUnsupported", message);
        Assert.Contains("2", message);
        Assert.Equal(NotificationKind.Error, kind);
        Assert.Equal(song, Assert.Single(_queue.Items).Path);
    }

    [Fact]
    public async Task OpenPaths_InaccessibleFolder_ShowsMessage()
    {
        var song = Touch("song.mp3");
        var opener = Create((paths, _) => Task.FromResult(new ScanResult([new MediaItem(song, MediaKind.Audio)], 0, [@"C:\Private"])));

        await opener.OpenPathsAsync([_root]);

        var (message, _) = Assert.Single(_notifications.Shown);
        Assert.Equal("error.inaccessibleFolders|1", message);
        Assert.Equal(song, Assert.Single(_queue.Items).Path);
    }

    [Fact]
    public async Task OpenPaths_NothingPlayable_DoesNotTouchQueue()
    {
        var keep = new MediaItem(Touch("keep.mp3"), MediaKind.Audio);
        await _player.PlayItemsAsync([keep], OpenBehavior.Replace);
        var doc = Touch("readme.txt");

        await Create().OpenPathsAsync([doc]);

        Assert.Same(keep, Assert.Single(_queue.Items));
        Assert.Same(keep, Assert.Single(_engine.Opened));
        Assert.Equal("error.skippedUnsupported|1", Assert.Single(_notifications.Shown).Message);
    }

    [Fact]
    public async Task OpenPaths_EmptyFolder_SaysNothingFound()
    {
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        await Create().OpenPathsAsync([Path.Combine(_root, "empty")]);

        Assert.Empty(_queue.Items);
        Assert.Equal("error.noMedia", Assert.Single(_notifications.Shown).Message);
    }

    [Fact]
    public async Task OpenPaths_IsBusyWhileScanning()
    {
        var gate = new TaskCompletionSource<ScanResult>();
        var opener = Create((_, _) => gate.Task);

        var open = opener.OpenPathsAsync([_root]);
        Assert.True(opener.IsBusy);

        gate.SetResult(new ScanResult([new MediaItem(Touch("x.mp3"), MediaKind.Audio)], 0, []));
        await open;
        Assert.False(opener.IsBusy);
    }

    [Fact]
    public async Task OpenPaths_NoPaths_DoesNothing()
    {
        var opener = Create();
        await opener.OpenPathsAsync([]);
        Assert.Empty(_notifications.Shown);
        Assert.False(opener.IsBusy);
    }

    // ------------------------------------------------------------------ engine still loading / failed

    [Fact]
    public async Task OpenPaths_WhileEngineLoading_WaitsForEngineThenPlays()
    {
        _engine.IsReady = false;
        _engine.InitializeGate = new TaskCompletionSource<bool>();
        _player = CreatePlayer();
        var init = _player.InitializeEngineAsync();
        var song = Touch("song.mp3");

        var open = Create().OpenPathsAsync([song]);
        await Task.Delay(50);
        Assert.False(open.IsCompleted);
        Assert.Empty(_queue.Items);
        Assert.Empty(_engine.Opened);

        _engine.InitializeGate.SetResult(true);
        await init;
        await open.WaitAsync(Timeout);

        Assert.Equal(song, Assert.Single(_queue.Items).Path);
        Assert.Equal(song, Assert.Single(_engine.Opened).Path);
        Assert.Empty(_notifications.Shown);
    }

    [Fact]
    public async Task OpenPaths_EngineFailed_ShowsVlcMissingOnce_AndKeepsQueue()
    {
        _engine.IsReady = false;
        _engine.InitializeGate = new TaskCompletionSource<bool>();
        _player = CreatePlayer();
        var keep = new MediaItem(Touch("keep.mp3"), MediaKind.Audio);
        _queue.AddRange([keep]);
        var init = _player.InitializeEngineAsync();

        var open = Create().OpenPathsAsync([Touch("a.mp3"), Touch("b.mp3")]);
        _engine.InitializeGate.SetResult(false);
        await init;
        await open.WaitAsync(Timeout);

        Assert.Same(keep, Assert.Single(_queue.Items));
        Assert.Empty(_engine.Opened);
        var (message, kind) = Assert.Single(_notifications.Shown);
        Assert.Equal("error.vlcMissing", message);
        Assert.Equal(NotificationKind.Error, kind);
    }

    // ------------------------------------------------------------------ overlapping opens

    [Fact]
    public async Task OpenPaths_SlowScanFinishingLast_DoesNotOverwriteLaterOpen()
    {
        var slow = new TaskCompletionSource<ScanResult>();
        var quick = new TaskCompletionSource<ScanResult>();
        var calls = 0;
        var opener = Create((_, _) => ++calls == 1 ? slow.Task : quick.Task);
        var folderSong = Touch("folder", "1.mp3");
        var dropped = Touch("dropped.mp3");

        var first = opener.OpenPathsAsync([Path.Combine(_root, "folder")]);
        var second = opener.OpenPathsAsync([dropped]);
        quick.SetResult(Found(dropped));
        await second.WaitAsync(Timeout);
        slow.SetResult(Found(folderSong));
        await first.WaitAsync(Timeout);

        Assert.Equal(dropped, Assert.Single(_queue.Items).Path);
        Assert.Equal(dropped, Assert.Single(_engine.Opened).Path);
        Assert.False(opener.IsBusy);
    }

    [Fact]
    public async Task OpenPaths_NewOpen_CancelsSupersededScan()
    {
        var tokens = new List<CancellationToken>();
        var gates = new List<TaskCompletionSource<ScanResult>>();
        var opener = Create((_, ct) =>
        {
            tokens.Add(ct);
            var gate = new TaskCompletionSource<ScanResult>();
            gates.Add(gate);
            ct.Register(() => gate.TrySetCanceled(ct));
            return gate.Task;
        });
        var song = Touch("song.mp3");

        var first = opener.OpenPathsAsync([_root]);
        var second = opener.OpenPathsAsync([song]);

        Assert.True(tokens[0].IsCancellationRequested);
        Assert.False(tokens[1].IsCancellationRequested);
        await first.WaitAsync(Timeout); // the cancelled open ends quietly
        Assert.True(opener.IsBusy);

        gates[1].SetResult(Found(song));
        await second.WaitAsync(Timeout);
        Assert.Equal(song, Assert.Single(_queue.Items).Path);
        Assert.Empty(_notifications.Shown);
        Assert.Empty(_logged);
        Assert.False(opener.IsBusy);
    }

    // ------------------------------------------------------------------ unexpected errors

    [Fact]
    public async Task OpenPaths_UnexpectedError_IsLoggedAndShownAsToast()
    {
        var boom = new InvalidOperationException("boom");
        var opener = Create((_, _) => Task.FromException<ScanResult>(boom));

        await opener.OpenPathsAsync([_root, Touch("x.mp3")]);

        var (error, count) = Assert.Single(_logged);
        Assert.Same(boom, error);
        Assert.Equal(2, count);
        var (message, kind) = Assert.Single(_notifications.Shown);
        Assert.Equal("error.unexpected", message);
        Assert.Equal(NotificationKind.Error, kind);
        Assert.False(opener.IsBusy);
    }

    [Fact]
    public async Task OpenPaths_CallerCancels_EndsQuietly()
    {
        using var cts = new CancellationTokenSource();
        var opener = Create((_, ct) => Task.FromCanceled<ScanResult>(ct.IsCancellationRequested ? ct : new CancellationToken(true)));
        cts.Cancel();

        await opener.OpenPathsAsync([Touch("x.mp3")], cts.Token);

        Assert.Empty(_logged);
        Assert.Empty(_notifications.Shown);
        Assert.Empty(_queue.Items);
    }
}
