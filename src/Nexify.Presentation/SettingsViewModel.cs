using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nexify.Core.Localization;
using Nexify.Core.Settings;

namespace Nexify.Presentation;

/// <summary>
/// Settings page (spec 3.1). Every change is saved immediately (spec 4.4) and takes effect at once
/// (theme and language live; default volume at the next start; seek step and open behaviour on next use).
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly ILocalizationService _loc;
    private readonly string _version;

    public SettingsViewModel(
        ISettingsService settings,
        IThemeService theme,
        ILocalizationService loc,
        IFileDialogService dialogs,
        string logFolder,
        string licensesFile)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _loc = loc ?? throw new ArgumentNullException(nameof(loc));
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(logFolder);
        ArgumentNullException.ThrowIfNull(licensesFile);

        _version = typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        OpenLogFolderCommand = new RelayCommand(() => dialogs.OpenInExplorer(logFolder));
        OpenLicensesCommand = new RelayCommand(() => dialogs.OpenFile(licensesFile));
        _loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(LanguageCode));
            OnPropertyChanged(nameof(VersionText));
        };
    }

    public IReadOnlyList<LanguageInfo> Languages => _loc.Available;

    public IReadOnlyList<int> SeekSteps { get; } = AppSettings.AllowedSeekSteps;

    public ThemeMode Theme
    {
        get => _settings.Current.Theme;
        set
        {
            if (value == Theme) return;
            _settings.Update(s => s with { Theme = value });
            _theme.Apply(value);
            OnPropertyChanged();
        }
    }

    public string LanguageCode
    {
        get => _loc.CurrentCode;
        set
        {
            if (string.IsNullOrEmpty(value) || string.Equals(value, _loc.CurrentCode, StringComparison.OrdinalIgnoreCase)) return;
            _loc.SetLanguage(value);
            _settings.Update(s => s with { Language = _loc.CurrentCode });
            OnPropertyChanged();
        }
    }

    /// <summary>0-100: the volume at startup (ruling R1).</summary>
    public int DefaultVolume
    {
        get => _settings.Current.DefaultVolume;
        set
        {
            var v = Math.Clamp(value, 0, 100);
            if (v != DefaultVolume) _settings.Update(s => s with { DefaultVolume = v });
            OnPropertyChanged();
        }
    }

    /// <summary>5, 10 or 30 seconds; other values are ignored.</summary>
    public int SeekStepSeconds
    {
        get => _settings.Current.SeekStepSeconds;
        set
        {
            if (!SeekSteps.Contains(value) || value == SeekStepSeconds)
            {
                OnPropertyChanged();
                return;
            }

            _settings.Update(s => s with { SeekStepSeconds = value });
            OnPropertyChanged();
        }
    }

    public OpenBehavior OpenBehavior
    {
        get => _settings.Current.OpenBehavior;
        set
        {
            if (value == OpenBehavior) return;
            _settings.Update(s => s with { OpenBehavior = value });
            OnPropertyChanged();
        }
    }

    /// <summary>"Version 0.1.0" in the current language.</summary>
    public string VersionText => _loc.Format("settings.version", _version);

    public RelayCommand OpenLogFolderCommand { get; }
    public RelayCommand OpenLicensesCommand { get; }
}
