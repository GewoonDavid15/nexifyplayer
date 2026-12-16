using Nexify.Core.Localization;
using Nexify.Core.Media;
using Nexify.Core.Playback;
using Nexify.Core.Recent;
using Nexify.Core.Settings;
using Nexify.Presentation;

namespace Nexify.Presentation.Tests;

/// <summary>Records calls and lets tests raise the engine events. Ready unless a test says otherwise.</summary>
public sealed class FakePlaybackEngine : IPlaybackEngine
{
    public List<MediaItem> Opened { get; } = [];
    public List<TimeSpan> Seeks { get; } = [];
    public List<TimeSpan> RelativeSeeks { get; } = [];
    public int StopCalls { get; private set; }
    public int ToggleCalls { get; private set; }

    /// <summary>When set, <see cref="InitializeAsync"/> waits for it; its result becomes <see cref="IsReady"/> (false = LibVLC failed).</summary>
    public TaskCompletionSource<bool>? InitializeGate { get; set; }

    public async Task InitializeAsync()
    {
        if (InitializeGate is { } gate) IsReady = await gate.Task;
    }

    public bool IsReady { get; set; } = true;
    public PlaybackState State { get; set; } = PlaybackState.Idle;
    public MediaItem? Current { get; private set; }
    public MediaKind? CurrentKind => Current?.Kind;
    public string? CurrentTitle { get; set; }
    public string? CurrentArtist { get; set; }
    public TimeSpan Position { get; set; }
    public TimeSpan Duration { get; set; }
    public int Volume { get; set; }
    public bool IsMuted { get; set; }
    public object? VideoSurfaceSource { get; set; }

    public Task OpenAsync(MediaItem item)
    {
        Opened.Add(item);
        Current = item;
        State = PlaybackState.Opening;
        Position = TimeSpan.Zero;
        return Task.CompletedTask;
    }

    public void Play() => State = PlaybackState.Playing;
    public void Pause() => State = PlaybackState.Paused;
    public void TogglePlayPause() => ToggleCalls++;

    public void Stop()
    {
        StopCalls++;
        State = PlaybackState.Stopped;
    }

    public void Seek(TimeSpan position)
    {
        Seeks.Add(position);
        Position = position;
    }

    public void SeekRelative(TimeSpan delta) => RelativeSeeks.Add(delta);

    public event EventHandler<PlaybackState>? StateChanged;
    public event EventHandler<TimeSpan>? PositionChanged;
    public event EventHandler<TimeSpan>? DurationChanged;
    public event EventHandler? EndReached;
    public event EventHandler<PlaybackError>? PlaybackFailed;
    public event EventHandler? MetadataChanged;

    public void RaiseState(PlaybackState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }

    public void RaisePosition(TimeSpan position)
    {
        Position = position;
        PositionChanged?.Invoke(this, position);
    }

    public void RaiseDuration(TimeSpan duration)
    {
        Duration = duration;
        DurationChanged?.Invoke(this, duration);
    }

    public void RaiseEndReached()
    {
        State = PlaybackState.Ended;
        EndReached?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseFailed(PlaybackErrorReason reason)
    {
        State = PlaybackState.Error;
        PlaybackFailed?.Invoke(this, new PlaybackError(Current, reason, null));
    }

    /// <summary>A failure for a specific (possibly no longer current) item.</summary>
    public void RaiseFailedFor(MediaItem item, PlaybackErrorReason reason)
        => PlaybackFailed?.Invoke(this, new PlaybackError(item, reason, null));

    public void RaiseMetadata() => MetadataChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
    }
}

public sealed class SyncDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>Holds posted actions until <see cref="Flush"/>, to simulate events that wait in the UI queue.</summary>
public sealed class DeferredDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _pending = new();
    public bool Deferring { get; set; }
    public int PendingCount { get { lock (_pending) return _pending.Count; } }

    public void Post(Action action)
    {
        if (Deferring) { lock (_pending) _pending.Enqueue(action); }
        else action();
    }

    public void Flush()
    {
        Deferring = false;
        while (true)
        {
            Action? a;
            lock (_pending) if (!_pending.TryDequeue(out a)) break;
            a();
        }
    }
}

public sealed class FakeSettingsService : ISettingsService
{
    public AppSettings Current { get; private set; } = new();
    public bool LoadedFromCorruptFile => false;
    public int ImmediateUpdates { get; private set; }
    public int DebouncedUpdates { get; private set; }

    public FakeSettingsService(AppSettings? initial = null) => Current = initial ?? new AppSettings();

    public void Load()
    {
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        ImmediateUpdates++;
        Current = change(Current);
        Changed?.Invoke(this, Current);
    }

    public void UpdateDebounced(Func<AppSettings, AppSettings> change)
    {
        DebouncedUpdates++;
        Current = change(Current);
        Changed?.Invoke(this, Current);
    }

    public void Flush()
    {
    }

    public event EventHandler<AppSettings>? Changed;
}

public sealed class FakeRecentFiles : IRecentFilesService
{
    private readonly List<RecentFile> _items = [];

    public List<MediaItem> Added { get; } = [];
    public int ClearCalls { get; private set; }
    public bool LoadedFromCorruptFile => false;
    public List<string> Removed { get; } = [];

    public void Load()
    {
    }

    public IReadOnlyList<RecentFile> GetVisible() => [.. _items];

    public void Add(MediaItem item)
    {
        Added.Add(item);
        _items.RemoveAll(r => r.Path == item.Path);
        _items.Insert(0, new RecentFile(item.Path, item.Kind, DateTimeOffset.UtcNow));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(string path)
    {
        Removed.Add(path);
        if (_items.RemoveAll(r => r.Path == path) > 0) Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        ClearCalls++;
        _items.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;
}

/// <summary>Returns "key" or "key|arg1|arg2", so tests can check which text was used.</summary>
public sealed class FakeLocalization : ILocalizationService
{
    public IReadOnlyList<LanguageInfo> Available { get; } = [new("en", "English"), new("nl", "Nederlands")];
    public string CurrentCode { get; private set; } = "en";

    public void SetLanguage(string code)
    {
        if (Available.All(l => l.Code != code)) return;
        CurrentCode = code;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string this[string key] => key;
    public string Format(string key, params object[] args) => string.Join("|", [key, .. args.Select(a => a.ToString())]);

    public event EventHandler? LanguageChanged;
}

public sealed class RecordingNotifications : INotificationService
{
    public List<(string Message, NotificationKind Kind)> Shown { get; } = [];
    public void Show(string message, NotificationKind kind = NotificationKind.Info) => Shown.Add((message, kind));
}

public sealed class FakeThemeService : IThemeService
{
    public List<ThemeMode> Applied { get; } = [];
    public ThemeMode Mode { get; private set; } = ThemeMode.Dark;
    public bool IsDarkEffective => Mode != ThemeMode.Light;

    public void Apply(ThemeMode mode)
    {
        Applied.Add(mode);
        Mode = mode;
        EffectiveThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? EffectiveThemeChanged;
}

public sealed class FakeFileDialogs : IFileDialogService
{
    public IReadOnlyList<string> FilesToPick { get; set; } = [];
    public string? FolderToPick { get; set; }
    public List<string> Explored { get; } = [];
    public List<string> OpenedFiles { get; } = [];

    public IReadOnlyList<string> PickFiles() => FilesToPick;
    public string? PickFolder() => FolderToPick;
    public void OpenInExplorer(string path) => Explored.Add(path);
    public void OpenFile(string path) => OpenedFiles.Add(path);
}
