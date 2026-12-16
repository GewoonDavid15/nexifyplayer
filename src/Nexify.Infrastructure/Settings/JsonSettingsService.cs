using System.Text.Json;
using System.Text.Json.Serialization;
using Nexify.Core.Settings;
using Serilog;

namespace Nexify.Infrastructure.Settings;

public sealed class JsonSettingsService : ISettingsService, IDisposable
{
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(500);

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    private readonly AppPaths _paths;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly ITimer _timer;
    private readonly StoredJsonFile _file;
    private AppSettings _current = new();
    private bool _pending;

    /// <param name="readFile">Reads the settings file; tests inject one to simulate read errors.</param>
    public JsonSettingsService(AppPaths paths, ILogger log, TimeProvider? time = null, Func<string, string>? readFile = null)
    {
        _paths = paths;
        _log = log;
        _file = new StoredJsonFile(paths.SettingsFile, log, readFile);
        _timer = (time ?? TimeProvider.System).CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public AppSettings Current { get { lock (_gate) return _current; } }

    public bool LoadedFromCorruptFile { get; private set; }

    public event EventHandler<AppSettings>? Changed;

    public void Load()
    {
        LoadedFromCorruptFile = false;
        AppSettings loaded = new();

        try
        {
            if (_file.Read() is { } json)
            {
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed is null) throw new JsonException("settings file contained null");
                loaded = parsed.Normalized();
            }
        }
        catch (JsonException ex)
        {
            _log.Warning(ex, "Settings file is corrupt, resetting to defaults");
            _file.Preserve();
            LoadedFromCorruptFile = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Treated like a corrupt file: never write defaults over a file we could not read.
            _log.Error(ex, "Could not read settings file, resetting to defaults");
            _file.Preserve();
            LoadedFromCorruptFile = true;
        }

        lock (_gate)
        {
            _pending = false;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _current = loaded;
        }
    }

    // All state changes, timer changes and file writes happen under _gate, so saves are serialized
    // and always write the latest value.
    public void Update(Func<AppSettings, AppSettings> change)
    {
        AppSettings updated;
        lock (_gate)
        {
            updated = _current = change(_current).Normalized();
            _pending = false;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Save(updated);
        }
        Changed?.Invoke(this, updated);
    }

    public void UpdateDebounced(Func<AppSettings, AppSettings> change)
    {
        AppSettings updated;
        lock (_gate)
        {
            updated = _current = change(_current).Normalized();
            _pending = true;
            _timer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke(this, updated);
    }

    public void Flush()
    {
        lock (_gate)
        {
            if (!_pending) return;
            _pending = false;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Save(_current);
        }
    }

    /// <summary>Writes any pending change (settings are always saved on exit) and stops the timer.</summary>
    public void Dispose()
    {
        Flush();
        _timer.Dispose();
    }

    private void OnTimer(object? state) => Flush();

    private void Save(AppSettings settings)
    {
        if (!_file.CanWrite()) return;
        try
        {
            AtomicFileWriter.WriteAllText(_paths.SettingsFile, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error(ex, "Could not save settings");
        }
    }
}
