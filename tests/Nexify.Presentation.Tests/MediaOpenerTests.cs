using Nexify.Core.Media;
using Nexify.Core.Queue;
using Nexify.Core.Settings;
using Xunit;

namespace Nexify.Presentation.Tests;

public sealed class MediaOpenerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nexify-opener-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlaybackEngine _engine = new();
    private readonly PlayQueue _queue = new(new Random(1));
    private readonly FakeSettingsService _settings = new();
    private readonly RecordingNotifications _notifications = new();
    private readonly PlayerViewModel _player;

    public MediaOpenerTests()
    {
        Directory.CreateDirectory(_root);
        _player = new PlayerViewModel(_engine, _queue, _settings, new FakeRecentFiles(), new FakeLocalization(), _notifications, new SyncDispatcher());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private MediaOpener Create() => new(_player, _settings, _notifications, new FakeLocalization());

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
        var opener = new MediaOpener(_player, _settings, _notifications, new FakeLocalization(),
            (paths, _) => Task.FromResult(new ScanResult([new MediaItem(song, MediaKind.Audio)], 0, [@"C:\Private"])));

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
        var opener = new MediaOpener(_player, _settings, _notifications, new FakeLocalization(), (_, _) => gate.Task);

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
}
