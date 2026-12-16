using System.IO;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using Xunit;
using Xunit.Abstractions;
using static Nexify.App.UiTests.UiTestHelpers;

namespace Nexify.App.UiTests;

/// <summary>
/// UI smoke tests (spec 6.3). Each test starts the app (NEXIFY_APP_EXE; in CI the published x64 build) with
/// NEXIFY_DATA_DIR pointing to a new temporary directory and closes it again when the session is disposed.
/// </summary>
public sealed class SmokeTests(ITestOutputHelper output)
{
    [WindowsOnlyFact]
    public void Starts_MainWindowVisibleWithin15s()
    {
        using var session = AppSession.StartFresh(output, startTimeout: TimeSpan.FromSeconds(15));

        Assert.Equal("MainWindow", session.Window.AutomationId);
        Assert.True(session.TimeToWindow <= TimeSpan.FromSeconds(15), $"main window took {session.TimeToWindow.TotalSeconds:0.0} s");
        Assert.False(session.Window.IsOffscreen, "the main window should be on screen");
        var bounds = session.Window.BoundingRectangle;
        Assert.True(bounds.Width > 0 && bounds.Height > 0, $"the main window has no size ({bounds})");
        Assert.NotNull(session.Window.FindFirstDescendant(cf => cf.ByAutomationId("Nav.Home")));
    }

    [WindowsOnlyFact]
    public void Settings_ThemeLight_PersistsToSettingsJson()
    {
        using var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800);

        session.Select("Nav.Settings");
        var light = WaitFor(session, "Settings.Theme.Light").AsRadioButton();
        light.IsChecked = true;

        var settings = Path.Combine(session.DataDir, "settings.json");
        Assert.True(
            WaitUntil(() => ReadTheme(settings) == "light", TimeSpan.FromSeconds(5)),
            $"settings.json does not contain \"theme\": \"light\" within 5 s (theme: {ReadTheme(settings) ?? "<unreadable>"})");
    }

    [WindowsOnlyFact]
    public void Settings_LanguageEnglish_ChangesNavLabel()
    {
        using var session = AppSession.Start(output, theme: "dark", language: "nl", width: 1280, height: 800);

        Assert.Equal("Instellingen", session.Find("Nav.Settings").Name);
        session.Select("Nav.Settings");
        WaitFor(session, "Settings.Language").AsComboBox().Select("English");

        Assert.True(
            WaitUntil(() => session.Find("Nav.Settings").Name == "Settings", TimeSpan.FromSeconds(5)),
            $"Nav.Settings is still '{session.Find("Nav.Settings").Name}'");
    }

    [WindowsOnlyFact]
    public void StartWithFile_PositionAdvances()
    {
        var media = Environment.GetEnvironmentVariable("NEXIFY_TEST_MEDIA");
        Assert.False(string.IsNullOrEmpty(media), "NEXIFY_TEST_MEDIA is not set (generate it with tests/media/generate-test-media.ps1)");
        var tone = Path.Combine(media!, "tone.mp3");
        Assert.True(File.Exists(tone), $"{tone} not found");

        // An audio file, so the test needs no GPU.
        using var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, args: [tone]);

        string Position() => session.Window.FindFirstDescendant(cf => cf.ByAutomationId("Transport.Position"))?.Name ?? string.Empty;
        var advanced = WaitUntil(() => Position() is { Length: > 0 } p && p != "0:00", TimeSpan.FromSeconds(5));
        output.WriteLine($"Transport.Position: '{Position()}'");
        Assert.True(advanced, $"Transport.Position did not advance within 5 s (still '{Position()}')");
        Assert.True(session.Find("Transport.PlayPause").IsEnabled, "Transport.PlayPause should be enabled while playing");
    }

    private static AutomationElement WaitFor(AppSession session, string automationId)
    {
        AutomationElement? element = null;
        Assert.True(
            WaitUntil(() => (element = session.Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId))) is not null, TimeSpan.FromSeconds(5)),
            $"{automationId} not found");
        return element!;
    }

    /// <summary>The "theme" value in settings.json, or null while the file is missing or being replaced.</summary>
    private static string? ReadTheme(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(ReadShared(path));
            return doc.RootElement.TryGetProperty("theme", out var theme) ? theme.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
