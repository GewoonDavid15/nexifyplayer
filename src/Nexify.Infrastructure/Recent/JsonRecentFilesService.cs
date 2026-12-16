using System.Text.Json;
using Nexify.Core.Media;
using Nexify.Core.Recent;
using Nexify.Infrastructure.Settings;
using Serilog;

namespace Nexify.Infrastructure.Recent;

public sealed class JsonRecentFilesService : IRecentFilesService
{
    public const int MaxItems = 20;

    private sealed record Store(int SchemaVersion, List<RecentFile> Items);

    private readonly AppPaths _paths;
    private readonly ILogger _log;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly StoredJsonFile _file;
    private List<RecentFile> _items = [];

    /// <param name="readFile">Reads the recent file; tests inject one to simulate read errors.</param>
    public JsonRecentFilesService(AppPaths paths, ILogger log, TimeProvider? time = null, Func<string, string>? readFile = null)
    {
        _paths = paths;
        _log = log;
        _file = new StoredJsonFile(paths.RecentFile, log, readFile);
        _time = time ?? TimeProvider.System;
    }

    public event EventHandler? Changed;

    /// <summary>True when the last <see cref="Load"/> found a corrupt or unreadable file (a copy is kept).</summary>
    public bool LoadedFromCorruptFile { get; private set; }

    public void Load()
    {
        var loaded = new List<RecentFile>();
        LoadedFromCorruptFile = false;

        try
        {
            if (_file.Read() is { } json)
            {
                var store = JsonSerializer.Deserialize<Store>(json, JsonSettingsService.JsonOptions);
                if (store is null) throw new JsonException("recent file contained null");
                loaded = (store.Items ?? [])
                    .Where(i => i is not null && !string.IsNullOrEmpty(i.Path))
                    .Take(MaxItems)
                    .ToList();
            }
        }
        catch (JsonException ex)
        {
            _log.Warning(ex, "Recent files list is corrupt, starting empty");
            _file.Preserve();
            LoadedFromCorruptFile = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Treated like a corrupt file: never write an empty list over a file we could not read.
            _log.Error(ex, "Could not read recent files list, starting empty");
            _file.Preserve();
            LoadedFromCorruptFile = true;
        }

        lock (_gate) _items = loaded;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<RecentFile> GetVisible()
    {
        List<RecentFile> snapshot;
        lock (_gate) snapshot = [.. _items];
        return snapshot.Where(i => File.Exists(i.Path)).ToList();
    }

    public void Add(MediaItem item)
    {
        lock (_gate)
        {
            _items.RemoveAll(i => SamePath(i.Path, item.Path));
            _items.Insert(0, new RecentFile(item.Path, item.Kind, _time.GetUtcNow()));
            if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(string path)
    {
        bool removed;
        lock (_gate)
        {
            removed = _items.RemoveAll(i => SamePath(i.Path, path)) > 0;
            if (removed) Save();
        }
        if (removed) Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        lock (_gate)
        {
            _items.Clear();
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Save()
    {
        if (!_file.CanWrite()) return;
        try
        {
            var json = JsonSerializer.Serialize(new Store(1, _items), JsonSettingsService.JsonOptions);
            AtomicFileWriter.WriteAllText(_paths.RecentFile, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error(ex, "Could not save recent files list");
        }
    }
}
