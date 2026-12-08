using CommunityToolkit.Mvvm.ComponentModel;
using Nexify.Core.Localization;
using Nexify.Core.Media;
using Nexify.Core.Settings;

namespace Nexify.Presentation;

/// <summary>
/// Opens files and folders (spec 4.2) from the dialogs, drag and drop, the recent list and the command line:
/// scans off the UI thread, then plays the media according to the "replace or append" setting and reports what was skipped.
/// </summary>
/// <remarks>Call on the UI thread: the continuation after the scan touches the player.</remarks>
public sealed partial class MediaOpener : ObservableObject
{
    private readonly PlayerViewModel _player;
    private readonly ISettingsService _settings;
    private readonly INotificationService _notify;
    private readonly ILocalizationService _loc;
    private readonly Func<IEnumerable<string>, CancellationToken, Task<ScanResult>> _classify;
    private int _running;

    public MediaOpener(PlayerViewModel player, ISettingsService settings, INotificationService notify, ILocalizationService loc)
        : this(player, settings, notify, loc, FolderScanner.ClassifyPathsAsync)
    {
    }

    /// <param name="classify">Turns the paths into media items (default <see cref="FolderScanner.ClassifyPathsAsync"/>).</param>
    public MediaOpener(
        PlayerViewModel player,
        ISettingsService settings,
        INotificationService notify,
        ILocalizationService loc,
        Func<IEnumerable<string>, CancellationToken, Task<ScanResult>> classify)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _loc = loc ?? throw new ArgumentNullException(nameof(loc));
        _classify = classify ?? throw new ArgumentNullException(nameof(classify));
    }

    /// <summary>True while a scan is running (loading indicator on Home).</summary>
    [ObservableProperty]
    private bool _isBusy;

    public async Task OpenPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0) return;

        ScanResult result;
        _running++;
        IsBusy = true;
        try
        {
            result = await _classify(list, ct);
        }
        finally
        {
            _running--;
            IsBusy = _running > 0;
        }

        ct.ThrowIfCancellationRequested();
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
