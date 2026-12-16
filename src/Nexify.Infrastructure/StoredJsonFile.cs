using Serilog;

namespace Nexify.Infrastructure;

/// <summary>
/// Reading and protecting one stored JSON file (spec 4.4). A read is retried a few times, because
/// a virus scanner or sync client can hold the file briefly. A file that is corrupt or stays
/// unreadable is kept as <c>*.corrupt.json</c> before it is ever written over; when even that copy
/// cannot be made yet, writes are skipped until it can, so the user's file is never lost silently.
/// </summary>
internal sealed class StoredJsonFile
{
    private const int ReadAttempts = 3;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly string _path;
    private readonly Func<string, string> _read;
    private readonly ILogger _log;
    private bool _mustPreserve;

    public StoredJsonFile(string path, ILogger log, Func<string, string>? readFile = null)
    {
        _path = path;
        _log = log;
        _read = readFile ?? File.ReadAllText;
    }

    /// <summary>The file's text, or null when it does not exist.</summary>
    /// <exception cref="IOException">Still unreadable after the retries.</exception>
    /// <exception cref="UnauthorizedAccessException">Still not accessible after the retries.</exception>
    public string? Read()
    {
        for (var attempt = 1; ; attempt++)
        {
            if (!File.Exists(_path)) return null;
            try
            {
                return _read(_path);
            }
            catch (Exception ex) when (attempt < ReadAttempts && ex is IOException or UnauthorizedAccessException)
            {
                _log.Warning(ex, "Could not read {Path} (attempt {Attempt}), retrying", _path, attempt);
                Thread.Sleep(RetryDelay);
            }
        }
    }

    /// <summary>Keeps a copy of the current (corrupt or unreadable) file; if that fails now, before the next write.</summary>
    public void Preserve() => _mustPreserve = !TryPreserve();

    /// <summary>True when the file may be written; first keeps the copy that <see cref="Preserve"/> still owes.</summary>
    public bool CanWrite()
    {
        if (_mustPreserve) _mustPreserve = !TryPreserve();
        return !_mustPreserve;
    }

    private bool TryPreserve()
    {
        if (!File.Exists(_path)) return true;
        try
        {
            CorruptFile.Quarantine(_path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error(ex, "Could not keep a copy of {Path}; it will not be overwritten", _path);
            return false;
        }
    }
}
