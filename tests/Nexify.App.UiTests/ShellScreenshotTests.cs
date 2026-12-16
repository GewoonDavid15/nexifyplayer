using System.IO;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using Xunit;
using Xunit.Abstractions;
using static Nexify.App.UiTests.UiTestHelpers;

namespace Nexify.App.UiTests;

/// <summary>
/// Launches the built app (NEXIFY_APP_EXE, or the Nexify.App build output next to this test project) with an
/// isolated NEXIFY_DATA_DIR and saves screenshots of the shell for visual review (CI artifact "screenshots").
/// Screenshots go to NEXIFY_SCREENSHOT_DIR (default: %TEMP%\nexify-screenshots).
/// </summary>
public sealed class ShellScreenshotTests(ITestOutputHelper output)
{
    [WindowsOnlyFact]
    public void Shell_Screenshots()
    {
        var dir = ScreenshotDir();
        output.WriteLine($"Screenshots: {dir}");
        output.WriteLine($"Primary screen: {System.Windows.SystemParameters.PrimaryScreenWidth} x {System.Windows.SystemParameters.PrimaryScreenHeight} DIP");

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800))
        {
            session.Shot(dir, "01-dark-home-1280x800");
            session.Select("Nav.NowPlaying");
            session.Shot(dir, "02-dark-nowplaying-1280x800");
            session.Select("Nav.Settings");
            session.Shot(dir, "03-dark-settings-1280x800");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 860, height: 600))
        {
            session.Shot(dir, "04-dark-compact-860x600");
            session.Hover("Nav.NowPlaying", TimeSpan.FromMilliseconds(1200));
            session.Shot(dir, "07-dark-compact-tooltip", parkPointer: false);
            session.Hover("TitleBar.Maximize", TimeSpan.FromMilliseconds(400));
            session.Shot(dir, "08-dark-maximize-hover", parkPointer: false);
        }

        using (var session = AppSession.Start(output, theme: "light", language: "nl", width: 1280, height: 800))
        {
            session.Shot(dir, "05-light-home-nl-1280x800");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, maximized: true))
        {
            session.Shot(dir, "06-dark-maximized");
        }
    }

    /// <summary>
    /// Player screenshots with real media (NEXIFY_SHOWCASE_MEDIA, generated in CI): video on Now playing with a queue,
    /// audio playing on Home, error toasts, the queue context menu and the light theme.
    /// </summary>
    [WindowsOnlyFact]
    public void Player_Screenshots()
    {
        if (Environment.GetEnvironmentVariable("NEXIFY_SHOWCASE_MEDIA") is not { Length: > 0 } media || !Directory.Exists(media))
        {
            output.WriteLine("NEXIFY_SHOWCASE_MEDIA not set; skipping player screenshots");
            return;
        }

        var dir = ScreenshotDir();
        string M(string name) => Path.Combine(media, name);
        string[] videoQueue = [M("Nexify Demo.mp4"), M("Evening Drive.mp3"), M("Morning Light.flac"), M("City Lights.mp4"), M("Night Walk.ogg")];
        string[] audioQueue = [M("Evening Drive.mp3"), M("Morning Light.flac"), M("Nexify Demo.mp4"), M("Night Walk.ogg")];

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, args: videoQueue))
        {
            session.WaitForPlayback("Nexify Demo");
            session.Select("Nav.NowPlaying");
            Thread.Sleep(1500);
            session.Shot(dir, "09-dark-nowplaying-video");

            session.RightClickQueueRow(2);
            session.Shot(dir, "10-dark-queue-contextmenu", parkPointer: false);
            Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE); // Type = down + up (Press leaves it held)
            Thread.Sleep(300);

            // Drag "City Lights" (row 4) above "Evening Drive" (row 2).
            session.DragQueueRow(3, 1, dir);
            var order = session.QueueRowNames();
            output.WriteLine("Queue after drag: " + string.Join(", ", order));
            Assert.Equal(["Nexify Demo", "City Lights", "Evening Drive", "Morning Light", "Night Walk"], order);

            // Double-click plays a row.
            session.DoubleClickQueueRow(2);
            session.WaitForPlayback("Evening Drive");
            session.Shot(dir, "10b-dark-queue-after-drag-and-doubleclick");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, args: audioQueue))
        {
            session.WaitForPlayback("Evening Drive");
            Thread.Sleep(3000); // let the time progress
            session.Shot(dir, "11-dark-home-audio-playing");
            session.Select("Nav.NowPlaying");
            session.Shot(dir, "12-dark-nowplaying-audio");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800,
                   args: [M("Missing Song.mp3"), M("Old Recording.wav"), M("Evening Drive.mp3")]))
        {
            Assert.True(
                WaitUntil(() => session.Window.FindAllDescendants(cf => cf.ByAutomationId("Toast.Message")).Length >= 2, TimeSpan.FromSeconds(20)),
                "expected two error toasts for the missing files");
            session.WaitForPlayback("Evening Drive");
            session.Shot(dir, "13-dark-toasts");
        }

        using (var session = AppSession.Start(output, theme: "light", language: "nl", width: 1280, height: 800, args: videoQueue))
        {
            session.WaitForPlayback("Nexify Demo");
            session.Select("Nav.NowPlaying");
            Thread.Sleep(1500);
            session.Shot(dir, "14-light-nowplaying-video-nl");
        }

        using (var session = AppSession.Start(output, theme: "light", language: "en", width: 860, height: 600, args: audioQueue))
        {
            session.WaitForPlayback("Evening Drive");
            session.Select("Nav.NowPlaying");
            session.Shot(dir, "15-light-nowplaying-audio-compact");
        }
    }

    /// <summary>
    /// Home with a recent list built by really playing files (N = next via the keyboard shortcut), the drop zone while
    /// files are dragged onto it and the result of the drop, Ctrl+, and a live theme/language switch on Settings.
    /// </summary>
    [WindowsOnlyFact]
    public void Home_RecentAndDrop_Screenshots()
    {
        if (Environment.GetEnvironmentVariable("NEXIFY_SHOWCASE_MEDIA") is not { Length: > 0 } media || !Directory.Exists(media))
        {
            output.WriteLine("NEXIFY_SHOWCASE_MEDIA not set; skipping home screenshots");
            return;
        }

        var dir = ScreenshotDir();
        string M(string name) => Path.Combine(media, name);
        using var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800,
            args: [M("Evening Drive.mp3"), M("Morning Light.flac"), M("Night Walk.ogg"), M("Nexify Demo.mp4")]);

        session.WaitForPlayback("Evening Drive");
        foreach (var next in new[] { "Morning Light", "Night Walk", "Nexify Demo" })
        {
            session.Key(FlaUI.Core.WindowsAPI.VirtualKeyShort.KEY_N);
            session.WaitForPlayback(next);
        }

        session.Key(FlaUI.Core.WindowsAPI.VirtualKeyShort.SPACE); // pause
        session.Select("Nav.Home");
        Thread.Sleep(500);
        session.Shot(dir, "16-dark-home-recent");
        var recentRows = WaitUntil(() => session.Find("Home.RecentList").FindAllChildren().Length == 4, TimeSpan.FromSeconds(5));
        if (!recentRows)
        {
            var list = session.Window.FindFirstDescendant(cf => cf.ByAutomationId("Home.RecentList"));
            output.WriteLine("Home.RecentList: " + (list is null ? "not found" : string.Join(" | ",
                list.FindAllDescendants().Select(e => $"{e.ControlType}:{e.Properties.AutomationId.ValueOrDefault}:{e.Properties.Name.ValueOrDefault}"))));
        }

        Assert.True(recentRows, "expected four recent files");

        session.Hover("Home.RecentItem", TimeSpan.FromMilliseconds(500));
        session.Shot(dir, "17-dark-home-recent-hover", parkPointer: false);

        // Panels have no UIA peer, so the drop target is the hint text in the middle of the drop zone.
        session.DropFiles([media], session.Find("Home.DropHint"), dir, "18-dark-home-dragging");
        session.WaitForPlayback("City Lights"); // the dropped folder, sorted naturally
        session.Shot(dir, "19-dark-home-after-drop");

        session.Key(FlaUI.Core.WindowsAPI.VirtualKeyShort.CONTROL, FlaUI.Core.WindowsAPI.VirtualKeyShort.OEM_COMMA);
        Thread.Sleep(400);
        session.Shot(dir, "20-dark-settings-en-via-ctrl-comma");

        session.Find("Settings.Theme.Light").Patterns.SelectionItem.Pattern.Select();
        session.Find("Settings.Language").AsComboBox().Select("Nederlands");
        Thread.Sleep(600);
        session.Shot(dir, "21-light-settings-nl-live-switch");

        session.Select("Nav.Home");
        session.Shot(dir, "22-light-home-recent-nl");
    }

    /// <summary>Settings in both themes and languages, at a narrow width, the settings-reset toast and the LibVLC error window.</summary>
    [WindowsOnlyFact]
    public void Pages_Screenshots()
    {
        var dir = ScreenshotDir();

        using (var session = AppSession.Start(output, theme: "dark", language: "nl", width: 1280, height: 800))
        {
            session.Select("Nav.Settings");
            session.Shot(dir, "23-dark-settings-nl");
        }

        using (var session = AppSession.Start(output, theme: "light", language: "en", width: 1280, height: 800))
        {
            session.Select("Nav.Settings");
            session.Shot(dir, "24-light-settings-en");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 860, height: 600))
        {
            session.Select("Nav.Settings");
            session.Shot(dir, "25-dark-settings-compact-860x600");
        }

        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, rawSettings: "{ \"theme\": \"light\", oops"))
        {
            Assert.True(
                WaitUntil(() => session.Window.FindAllDescendants(cf => cf.ByAutomationId("Toast.Message")).Length >= 1, TimeSpan.FromSeconds(10)),
                "expected the settings-reset toast");
            Assert.True(File.Exists(Path.Combine(session.DataDir, "settings.corrupt.json")), "the corrupt file should be kept");
            session.Shot(dir, "26-dark-settings-reset-toast");
        }

        // Native LibVLC removed: the app stays open with playback disabled and explains it in the error window.
        var noVlcExe = CopyAppWithout(relative => relative.StartsWith("libvlc" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, exe: noVlcExe))
        {
            Window? dialog = null;
            Assert.True(WaitUntil(() => (dialog = session.TopLevel("ErrorDialog")) is not null, TimeSpan.FromSeconds(20)),
                "expected the LibVLC error window");
            Thread.Sleep(500);
            session.Shot(dir, "27-dark-vlc-missing-dialog");
            dialog!.FindFirstDescendant(cf => cf.ByAutomationId("ErrorDialog.Close"))!.AsButton().Invoke();
            Thread.Sleep(600);
            Assert.Null(session.TopLevel("ErrorDialog"));
            session.Shot(dir, "28-dark-vlc-missing-after-close");
        }

        // A managed assembly missing: startup fails; the error window appears without the main window, then the app exits.
        var brokenExe = CopyAppWithout(relative => relative.Equals("LibVLCSharp.dll", StringComparison.OrdinalIgnoreCase));
        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, exe: brokenExe,
                   expectedWindowId: "ErrorDialog"))
        {
            session.Shot(dir, "29-startup-failure-dialog");
            session.Find("ErrorDialog.Close").AsButton().Invoke();
            Assert.True(WaitUntil(() => session.HasExited, TimeSpan.FromSeconds(10)), "the app should exit after a failed startup");
            Assert.Equal(1, session.ExitCode);
        }

        // Nexify.Presentation missing: OnStartup itself must still run, so the failure is logged, the error window shows
        // real text (not keys) and the app exits with code 1 instead of keeping the error window as its main window.
        var noPresentationExe = CopyAppWithout(relative => relative.Equals("Nexify.Presentation.dll", StringComparison.OrdinalIgnoreCase));
        using (var session = AppSession.Start(output, theme: "dark", language: "en", width: 1280, height: 800, exe: noPresentationExe,
                   expectedWindowId: "ErrorDialog"))
        {
            Thread.Sleep(500);
            session.Shot(dir, "30-startup-failure-presentation-missing");
            var title = session.Find("ErrorDialog.Title").Name;
            Assert.False(title.StartsWith("error.", StringComparison.Ordinal), $"the error window shows a raw key: {title}");
            session.Find("ErrorDialog.Close").AsButton().Invoke();
            Assert.True(WaitUntil(() => session.HasExited, TimeSpan.FromSeconds(10)), "the app should exit after a failed startup");
            Assert.Equal(1, session.ExitCode);
            var logs = Directory.Exists(Path.Combine(session.DataDir, "logs"))
                ? Directory.GetFiles(Path.Combine(session.DataDir, "logs"), "*.log")
                : [];
            Assert.Contains(logs, log => ReadShared(log).Contains("Startup failed", StringComparison.Ordinal));
        }

        foreach (var exe in new[] { noVlcExe, brokenExe, noPresentationExe })
        {
            try { Directory.Delete(Path.GetDirectoryName(exe)!, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    [WindowsOnlyFact]
    public void Shell_MaximizeButton_ReportsHtMaxButton_AndClickMaximizes()
    {
        using var session = AppSession.Start(output, theme: "dark", language: "en", width: 1000, height: 700);
        var button = session.Window.FindFirstDescendant(cf => cf.ByAutomationId("TitleBar.Maximize"))
            ?? throw new InvalidOperationException("TitleBar.Maximize not found");
        var center = Center(button.BoundingRectangle);
        var hwnd = session.Window.Properties.NativeWindowHandle.Value;

        // Snap Layouts: Windows asks WM_NCHITTEST; the maximize button must answer HTMAXBUTTON (9).
        var hit = SendMessage(hwnd, 0x0084, IntPtr.Zero, MakeLParam(center.X, center.Y)).ToInt64();
        Assert.Equal(9, hit);

        // Elsewhere in the caption the WindowChrome answers HTCAPTION (2).
        var caption = session.Window.BoundingRectangle;
        var captionHit = SendMessage(hwnd, 0x0084, IntPtr.Zero, MakeLParam(caption.Left + caption.Width / 2, caption.Top + 20)).ToInt64();
        Assert.Equal(2, captionHit);

        // A real click on the button still maximizes (handled via WM_NCLBUTTONDOWN/UP).
        Mouse.Click(center);
        Assert.True(
            WaitUntil(() => session.Window.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Maximized, TimeSpan.FromSeconds(5)),
            "window did not maximize after clicking the maximize button");

        var restore = Center(session.Window.FindFirstDescendant(cf => cf.ByAutomationId("TitleBar.Maximize"))!.BoundingRectangle);
        Mouse.Click(restore);
        Assert.True(
            WaitUntil(() => session.Window.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Normal, TimeSpan.FromSeconds(5)),
            "window did not restore after clicking the restore button");
    }

    private static IntPtr MakeLParam(int x, int y) => new((y << 16) | (x & 0xFFFF));

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private static string ScreenshotDir()
    {
        var dir = Environment.GetEnvironmentVariable("NEXIFY_SCREENSHOT_DIR") is { Length: > 0 } d
            ? d
            : Path.Combine(Path.GetTempPath(), "nexify-screenshots");
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// Copies the app's build output without some files, to reproduce a damaged installation for real:
    /// without the native LibVLC folder (spec 5 "LibVLC cannot be loaded") or without a managed assembly (startup failure).
    /// </summary>
    private static string CopyAppWithout(Func<string, bool> skip)
    {
        var sourceDir = Path.GetDirectoryName(LocateAppExe())!;
        var target = Path.Combine(Path.GetTempPath(), "nexify-broken-" + Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDir, file);
            if (skip(relative)) continue;
            var dest = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }

        return Path.Combine(target, "NexifyPlayer.exe");
    }
}
