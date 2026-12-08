using Nexify.Core.Settings;
using Xunit;

namespace Nexify.Presentation.Tests;

public sealed class SettingsViewModelTests
{
    private readonly FakeSettingsService _settings = new();
    private readonly FakeThemeService _theme = new();
    private readonly FakeLocalization _loc = new();
    private readonly FakeFileDialogs _dialogs = new();
    private readonly SettingsViewModel _vm;

    public SettingsViewModelTests()
    {
        _vm = new SettingsViewModel(_settings, _theme, _loc, _dialogs, logFolder: "/logs", licensesFile: "/app/THIRD-PARTY-NOTICES.md");
    }

    [Fact]
    public void Settings_ThemeChange_AppliesAndPersists()
    {
        _vm.Theme = ThemeMode.Light;

        Assert.Equal([ThemeMode.Light], _theme.Applied);
        Assert.Equal(ThemeMode.Light, _settings.Current.Theme);
        Assert.Equal(1, _settings.ImmediateUpdates);
    }

    [Fact]
    public void Settings_LanguageChange_SetsLanguage()
    {
        Assert.Equal(["en", "nl"], _vm.Languages.Select(l => l.Code));

        _vm.LanguageCode = "nl";

        Assert.Equal("nl", _loc.CurrentCode);
        Assert.Equal("nl", _settings.Current.Language);
    }

    [Fact]
    public void Settings_SeekStep_OnlyAllows5_10_30()
    {
        Assert.Equal([5, 10, 30], _vm.SeekSteps);

        _vm.SeekStepSeconds = 30;
        Assert.Equal(30, _settings.Current.SeekStepSeconds);

        _vm.SeekStepSeconds = 7;
        Assert.Equal(30, _vm.SeekStepSeconds);
        Assert.Equal(30, _settings.Current.SeekStepSeconds);
    }

    [Fact]
    public void Settings_DefaultVolumeAndOpenBehavior_Persist()
    {
        _vm.DefaultVolume = 140;
        Assert.Equal(100, _settings.Current.DefaultVolume);
        _vm.DefaultVolume = 35;
        Assert.Equal(35, _settings.Current.DefaultVolume);

        _vm.OpenBehavior = OpenBehavior.Append;
        Assert.Equal(OpenBehavior.Append, _settings.Current.OpenBehavior);
    }

    [Fact]
    public void Settings_LoadsCurrentValues()
    {
        var settings = new FakeSettingsService(new AppSettings { Theme = ThemeMode.System, DefaultVolume = 42, SeekStepSeconds = 10, OpenBehavior = OpenBehavior.Append });
        var vm = new SettingsViewModel(settings, _theme, _loc, _dialogs, "/logs", "/notices");

        Assert.Equal(ThemeMode.System, vm.Theme);
        Assert.Equal(42, vm.DefaultVolume);
        Assert.Equal(10, vm.SeekStepSeconds);
        Assert.Equal(OpenBehavior.Append, vm.OpenBehavior);
        Assert.Equal("en", vm.LanguageCode);
        Assert.Empty(_theme.Applied);
        Assert.Equal(0, settings.ImmediateUpdates);
    }

    [Fact]
    public void Settings_AboutCommands_UseDialogs_VersionFollowsLanguage()
    {
        _vm.OpenLogFolderCommand.Execute(null);
        _vm.OpenLicensesCommand.Execute(null);
        Assert.Equal(["/logs"], _dialogs.Explored);
        Assert.Equal(["/app/THIRD-PARTY-NOTICES.md"], _dialogs.OpenedFiles);

        Assert.Equal("settings.version|0.1.0", _vm.VersionText);
        var raised = new List<string?>();
        _vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        _vm.LanguageCode = "nl";
        Assert.Contains(nameof(SettingsViewModel.VersionText), raised);
    }
}
