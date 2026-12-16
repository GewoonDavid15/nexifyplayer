using CommunityToolkit.Mvvm.ComponentModel;
using Nexify.Core.Localization;
using Nexify.Core.Media;
using Nexify.Core.Settings;

namespace Nexify.Presentation;

/// <summary>
/// Opens files and folders (spec 4.2) from the dialogs, drag and drop, the recent list and the command line:
/// scans off the UI thread, then plays the media according to the "replace or append" setting and reports what was skipped.
/// </summary>
/// <remarks>
/// Call on the UI thread: the continuation after the scan touches the player. Only the latest open plays: a newer open
/// cancels the scan of an older one, and an older one that still finishes later is ignored.
/// </remarks>
public sealed partial class MediaOpener : ObservableObject
{
    private readonly PlayerViewModel _player;
    private readonly ISettingsService _settings;
    private readonly INotificationService _notify;
    private readonly ILocalizationService _loc;
    private readonly Action<Exception, int> _logFailure;
    private readonly Func<IEnumerable<string>, CancellationToken, Task<ScanResult>> _classify;
    private CancellationTokenSource? _latest;
    private int _running;

    /// <param name="logFailure">Logs an unexpected failure (the exception and the number of paths); it is also shown as a toast.</param>
    public MediaOpener(
        PlayerViewModel player,
        ISettingsService settings,
        INotificationService notify,
        ILocalizationService loc,
        Action<Exception, int> logFailure)
        : this(player, settings, notify, loc, logFailure, FolderScanner.ClassifyPathsAsync)
    {
    }

    /// <param name="classify">Turns the paths into media items (default <see cref="FolderScanner.ClassifyPathsAsync"/>).</param>
    internal MediaOpener(
        PlayerViewModel player,
        ISettingsService settings,
        INotificationService notify,
        ILocalizationService loc,
        Action<Exception, int> logFailure,
        Func<IEnumerable<string>, CancellationToken, Task<ScanResult>> classify)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _loc = loc ?? throw new ArgumentNullException(nameof(loc));
        _logFailure = logFailure ?? throw new ArgumentNullException(nameof(logFailure));
        _classify = classify ?? throw new ArgumentNullException(nameof(classify));
    }

    /// <summary>True while a scan is running (loading indicator on Home).</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>
    /// Scans <paramref name="paths"/> and plays what was found. Never throws: cancellation ends quietly and an unexpected
    /// failure is logged and shown as a toast, so every caller (dialogs, drop, recent list, command line) behaves the same.
    /// </summary>
    public async Task OpenPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0) return;

        // A newer open supersedes this one: cancel the older scan and remember which open is the latest.
        _latest?.Cancel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _latest = cts;
        try
        {
            await OpenCoreAsync(list, cts);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logFailure(ex, list.Count);
            _notify.Show(_loc["error.unexpected"], NotificationKind.Error);
        }
        finally
        {
            if (ReferenceEquals(_latest, cts)) _latest = null;
        }
    }

    private async Task OpenCoreAsync(List<string> paths, CancellationTokenSource cts)
    {
        var ct = cts.Token;
        ScanResult result;
        _running++;
        IsBusy = true;
        try
        {
            result = await _classify(paths, ct);
        }
        finally
        {
            _running--;
            IsBusy = _running > 0;
        }

        // LibVLC may still be loading (spec 4.1): wait for it instead of failing every item.
        await _player.WhenEngineInitialized;
        ct.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_latest, cts)) return;

        if (!_player.IsReady)
        {
            // Every item would fail the same way; say so once and leave the queue alone.
            _notify.Show(_loc["error.vlcMissing"], NotificationKind.Error);
            return;
        }

        if (result.UnsupportedCount > 0)
            _notify.Show(_loc.Format("error.skippedUnsupported", result.UnsupportedCount), NotificationKind.Error);
        if (result.InaccessibleFolders.Count > 0)
            _notify.Show(_loc.Format("error.inaccessibleFolders", result.InaccessibleFolders.Count), NotificationKind.Error);

        if (result.Items.Count == 0)
        {
            if (result.UnsupportedCount == 0 && result.InaccessibleFolders.Count == 0)
                _notify.Show(_loc["error.noMedia"], NotificationKind.Info);
            return;
        }

        await _player.PlayItemsAsync(result.Items, _settings.Current.OpenBehavior);
    }
}
