using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.UIA3;
using Xunit;
using Xunit.Abstractions;
using static Nexify.App.UiTests.UiTestHelpers;

namespace Nexify.App.UiTests;

// Shared by the smoke tests and the screenshot tests: starting the app (AppSession) and the helpers around it.

internal static class UiTestHelpers
{
    /// <summary>How long a test waits for the first window when it does not ask for a stricter limit.</summary>
    internal static readonly TimeSpan DefaultStartTimeout = TimeSpan.FromSeconds(20);

    internal static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    /// <summary>Reads a file that another process may still have open for writing (the log).</summary>
    internal static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (condition()) return true;
            Thread.Sleep(100);
        }

        return condition();
    }

    internal static string LocateAppExe()
    {
        if (Environment.GetEnvironmentVariable("NEXIFY_APP_EXE") is { Length: > 0 } exe)
        {
            return Path.GetFullPath(exe);
        }

        var baseDir = AppContext.BaseDirectory;
        var configs = baseDir.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            ? new[] { "Release", "Debug" }
            : new[] { "Debug", "Release" };
        for (var dir = new DirectoryInfo(baseDir); dir is not null; dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "NexifyPlayer.sln")))
            {
                continue;
            }

            foreach (var config in configs)
            {
                var candidate = Path.Combine(dir.FullName, "src", "Nexify.App", "bin", config, "net8.0-windows10.0.19041.0", "NexifyPlayer.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }

        throw new FileNotFoundException("NexifyPlayer.exe not found; set NEXIFY_APP_EXE or build src/Nexify.App.");
    }
}

/// <summary>One app process with its own temporary data directory.</summary>
internal sealed class AppSession : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly Application _app;
    private readonly Process _process;
    private readonly UIA3Automation _automation;
    private readonly string _dataDir;

    private AppSession(ITestOutputHelper output, Application app, Process process, UIA3Automation automation, Window window, string dataDir)
    {
        _output = output;
        _app = app;
        _process = process;
        _automation = automation;
        Window = window;
        _dataDir = dataDir;
    }

    public Window Window { get; }

    /// <summary>Time from launching the process until its first window was found.</summary>
    public TimeSpan TimeToWindow { get; private init; }

    public string DataDir => _dataDir;

    public bool HasExited => _process.HasExited;

    public int ExitCode
    {
        get
        {
            _process.WaitForExit();
            return _process.ExitCode;
        }
    }

    /// <summary>A window of the app process (e.g. the error dialog), or null. UIA lists an owned window under its owner.</summary>
    public Window? TopLevel(string automationId)
        => _app.GetAllTopLevelWindows(_automation).FirstOrDefault(w => w.AutomationId == automationId)
           ?? Window.FindFirstChild(cf => cf.ByAutomationId(automationId))?.AsWindow();

    public AutomationElement Find(string automationId)
        => Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
           ?? throw new InvalidOperationException($"{automationId} not found");

    public void Key(params FlaUI.Core.WindowsAPI.VirtualKeyShort[] keys)
    {
        Window.SetForeground();
        Thread.Sleep(100);
        if (keys.Length == 1) Keyboard.Type(keys[0]);
        else Keyboard.TypeSimultaneously(keys);
        Thread.Sleep(300);
    }

    /// <summary>
    /// Drags <paramref name="paths"/> from a helper window in the test process (a real OLE drag with
    /// <see cref="DataFormats"/>.FileDrop, like Explorer) onto <paramref name="target"/>; shoots mid-drag when asked.
    /// </summary>
    public void DropFiles(string[] paths, AutomationElement target, string? shotDir, string? shotName)
    {
        using var source = new DragSource(paths, left: 1460, top: 300);
        var start = source.Center;
        var end = Center(target.BoundingRectangle);
        Input.Move(start);
        Thread.Sleep(300);
        Input.Button(down: true);
        Thread.Sleep(100);
        for (var i = 1; i <= 4; i++)
        {
            Input.Move(new Point(start.X + i * 3, start.Y + i * 3)); // starts DoDragDrop in the helper window
            Thread.Sleep(60);
        }

        const int steps = 30;
        for (var i = 1; i <= steps; i++)
        {
            Input.Move(new Point(start.X + (end.X - start.X) * i / steps, start.Y + (end.Y - start.Y) * i / steps));
            Thread.Sleep(30);
        }

        for (var i = 0; i < 4; i++)
        {
            Input.Move(new Point(end.X + (i % 2 == 0 ? 3 : -3), end.Y));
            Thread.Sleep(60);
        }

        Thread.Sleep(300);
        if (shotDir is not null && shotName is not null) Shot(shotDir, shotName, parkPointer: false);
        Input.Button(down: false);
        Thread.Sleep(500);
    }

    /// <summary>
    /// Starts the app on a first run: an empty temporary data directory, so the app uses its own defaults
    /// (no settings.json written by the test).
    /// </summary>
    public static AppSession StartFresh(ITestOutputHelper output, string[]? args = null, TimeSpan? startTimeout = null)
        => Launch(output, NewDataDir(), args, exe: null, expectedWindowId: "MainWindow", startTimeout, "first run, default settings");

    /// <param name="rawSettings">Written as settings.json instead of the generated one (e.g. a corrupt file).</param>
    /// <param name="exe">The executable to launch (default <see cref="LocateAppExe"/>).</param>
    /// <param name="startTimeout">How long to wait for the first window (default <see cref="DefaultStartTimeout"/>).</param>
    public static AppSession Start(ITestOutputHelper output, string theme, string language, int width, int height, bool maximized = false,
        string[]? args = null, string? rawSettings = null, string? exe = null, string expectedWindowId = "MainWindow",
        TimeSpan? startTimeout = null)
    {
        var dataDir = NewDataDir();
        File.WriteAllText(Path.Combine(dataDir, "settings.json"), rawSettings ?? $$"""
            {
              "theme": "{{theme}}",
              "language": "{{language}}",
              "window": { "left": 0, "top": 0, "width": {{width}}, "height": {{height}}, "isMaximized": {{(maximized ? "true" : "false")}} }
            }
            """);

        return Launch(output, dataDir, args, exe, expectedWindowId, startTimeout,
            $"{theme}/{language}, {width}x{height}{(maximized ? ", maximized" : "")}");
    }

    private static string NewDataDir()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "nexify-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        return dataDir;
    }

    private static AppSession Launch(ITestOutputHelper output, string dataDir, string[]? args, string? exe, string expectedWindowId,
        TimeSpan? startTimeout, string description)
    {
        exe ??= LocateAppExe();
        output.WriteLine($"Launching {exe} (data {dataDir}, {description})");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var arg in args ?? [])
        {
            psi.ArgumentList.Add(arg);
        }

        psi.Environment["NEXIFY_DATA_DIR"] = dataDir;

        var launched = Stopwatch.StartNew();
        var app = Application.Launch(psi);
        // FlaUI wraps a Process it did not start, whose ExitCode throws; our own object with its handle opened now
        // (before the app can exit) can still read the exit code later.
        Process? process = null;
        var automation = new UIA3Automation();
        try
        {
            process = Process.GetProcessById(app.ProcessId);
            _ = process.Handle;
            var window = app.GetMainWindow(automation, startTimeout ?? DefaultStartTimeout)
                ?? throw new InvalidOperationException("main window did not appear");
            var timeToWindow = launched.Elapsed;
            output.WriteLine($"First window '{window.AutomationId}' after {timeToWindow.TotalSeconds:0.0} s");
            Assert.Equal(expectedWindowId, window.AutomationId);
            window.SetForeground();
            Thread.Sleep(1500); // first render, fonts, theme
            return new AppSession(output, app, process, automation, window, dataDir) { TimeToWindow = timeToWindow };
        }
        catch
        {
            DumpLogs(output, dataDir);
            automation.Dispose();
            if (!app.HasExited) app.Kill();
            app.Dispose();
            process?.Dispose();
            DeleteDirectory(dataDir);
            throw;
        }
    }

    public void Select(string automationId)
    {
        var item = Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"{automationId} not found");
        item.Patterns.SelectionItem.Pattern.Select();
        Thread.Sleep(600); // 150 ms transition + render
    }

    /// <summary>Waits until the transport bar shows <paramref name="title"/> and the time has started to run.</summary>
    public void WaitForPlayback(string title)
    {
        string Text(string id) => Window.FindFirstDescendant(cf => cf.ByAutomationId(id))?.Name ?? string.Empty;
        var playing = WaitUntil(
            () => Text("Transport.Title") == title && Text("Transport.Position") is { Length: > 0 } p && p != "0:00",
            TimeSpan.FromSeconds(25));
        _output.WriteLine($"Transport: title '{Text("Transport.Title")}', position {Text("Transport.Position")} / {Text("Transport.Duration")} (playing: {playing})");
        Assert.True(playing, $"'{title}' did not start playing");
    }

    private AutomationElement[] QueueRows()
    {
        var list = Window.FindFirstDescendant(cf => cf.ByAutomationId("Queue.List"))
            ?? throw new InvalidOperationException("Queue.List not found");
        return list.FindAllChildren(cf => cf.ByControlType(ControlType.ListItem));
    }

    private Point QueueRowCenter(int index)
    {
        var rows = QueueRows();
        Assert.True(rows.Length > index, $"queue has {rows.Length} rows");
        return Center(rows[index].BoundingRectangle);
    }

    public string[] QueueRowNames() => QueueRows().Select(r => r.Name).ToArray();

    public void RightClickQueueRow(int index)
    {
        Mouse.MoveTo(QueueRowCenter(index));
        Thread.Sleep(300);
        Mouse.RightClick();
        Thread.Sleep(600);
    }

    public void DoubleClickQueueRow(int index)
    {
        Mouse.MoveTo(QueueRowCenter(index));
        Thread.Sleep(200);
        Mouse.DoubleClick();
        Thread.Sleep(300);
    }

    /// <summary>
    /// Drags row <paramref name="from"/> onto the upper half of row <paramref name="to"/> (inserting before it).
    /// Uses SendInput for every step: OLE drag and drop (WPF DoDragDrop) cancels on the cursor jumps of SetCursorPos.
    /// </summary>
    public void DragQueueRow(int from, int to, string? shotDir = null)
    {
        var start = QueueRowCenter(from);
        var target = QueueRows()[to].BoundingRectangle;
        var end = new Point(target.Left + target.Width / 2, target.Top + target.Height / 4);
        Input.Move(start);
        Thread.Sleep(200);
        Input.Button(down: true);
        Thread.Sleep(100);
        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            Input.Move(new Point(start.X, start.Y + (end.Y - start.Y) * i / steps));
            Thread.Sleep(30);
        }

        for (var i = 0; i < 4; i++)
        {
            Input.Move(new Point(end.X + (i % 2 == 0 ? 2 : -2), end.Y));
            Thread.Sleep(50);
        }

        Input.Move(end);
        Thread.Sleep(250);
        if (shotDir is not null) Shot(shotDir, "10a-dark-queue-dragging", parkPointer: false);
        Input.Button(down: false);
        Thread.Sleep(400);
    }

    public void Hover(string automationId, TimeSpan wait)
    {
        var element = Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"{automationId} not found");
        Mouse.MoveTo(Center(element.BoundingRectangle));
        Thread.Sleep(wait);
    }

    public void Shot(string dir, string name, bool parkPointer = true)
    {
        var r = Window.BoundingRectangle;
        if (parkPointer)
        {
            // keep the pointer over the (non-interactive) logo so no hover state is captured
            Mouse.Position = new Point(r.Left + 30, r.Top + 20);
            Thread.Sleep(250);
        }

        var path = Path.Combine(dir, name + ".png");
        Capture.Element(Window).ToFile(path);
        _output.WriteLine($"Saved {path} ({r.Width} x {r.Height} px at {r.Left},{r.Top})");
    }

    public void Dispose()
    {
        try
        {
            if (!_app.HasExited) _app.Close();
            if (!_app.HasExited)
            {
                _app.WaitWhileMainHandleIsMissing(TimeSpan.FromSeconds(1));
            }

            var sw = Stopwatch.StartNew();
            while (!_app.HasExited && sw.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(100);
            if (!_app.HasExited)
            {
                _output.WriteLine("App did not exit within 10 s; killing it");
                _app.Kill();
            }
        }
        finally
        {
            _automation.Dispose();
            _app.Dispose();
            _process.Dispose();
            var settings = Path.Combine(_dataDir, "settings.json");
            if (File.Exists(settings)) _output.WriteLine("settings.json after exit:\n" + File.ReadAllText(settings));
            DumpLogs(_output, _dataDir);
            DeleteDirectory(_dataDir);
        }
    }

    /// <summary>Best effort: the app may still hold the log file for a moment after exiting.</summary>
    internal static void DeleteDirectory(string dir)
    {
        for (var attempt = 0; attempt < 5 && Directory.Exists(dir); attempt++)
        {
            try { Directory.Delete(dir, recursive: true); return; }
            catch (IOException) { Thread.Sleep(200); }
            catch (UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }

    private static void DumpLogs(ITestOutputHelper output, string dataDir)
    {
        var logs = Path.Combine(dataDir, "logs");
        if (!Directory.Exists(logs)) return;
        foreach (var file in Directory.GetFiles(logs))
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                output.WriteLine($"--- {Path.GetFileName(file)}\n{reader.ReadToEnd()}");
            }
            catch (IOException ex)
            {
                output.WriteLine($"--- {Path.GetFileName(file)}: {ex.Message}");
            }
        }
    }
}

/// <summary>A small WPF window on its own STA thread that starts a FileDrop drag when the left button moves over it.</summary>
internal sealed class DragSource : IDisposable
{
    private const double Size = 160;
    private readonly Thread _thread;
    private System.Windows.Window? _window;

    public DragSource(string[] paths, double left, double top)
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            var window = new System.Windows.Window
            {
                Title = "Nexify UI test drag source",
                Left = left,
                Top = top,
                Width = Size,
                Height = Size,
                WindowStyle = System.Windows.WindowStyle.ToolWindow,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Topmost = true,
                ShowInTaskbar = false,
                Background = System.Windows.Media.Brushes.SlateGray,
            };
            var dragging = false;
            window.MouseMove += (_, e) =>
            {
                if (dragging || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                dragging = true;
                var data = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, paths);
                System.Windows.DragDrop.DoDragDrop(window, data, System.Windows.DragDropEffects.Copy);
            };
            window.Closed += (_, _) => window.Dispatcher.InvokeShutdown();
            window.Show();
            _window = window;
            ready.Set();
            System.Windows.Threading.Dispatcher.Run();
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(10))) throw new InvalidOperationException("drag source window did not open");
        Thread.Sleep(500);
        // Screen pixels at 100 % scaling (CI); the window is DIP-positioned.
        Center = new Point((int)(left + Size / 2), (int)(top + Size / 2));
    }

    public Point Center { get; }

    public void Dispose()
    {
        if (_window is { } w) w.Dispatcher.Invoke(w.Close);
        _thread.Join(TimeSpan.FromSeconds(5));
    }
}

/// <summary>Raw mouse input through SendInput (absolute moves, left button).</summary>
internal static class Input
{
    private const uint InputMouse = 0;
    private const uint MouseMove = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, Absolute = 0x8000, VirtualDesk = 0x4000;

    public static void Move(Point p)
    {
        // Absolute coordinates are normalised to 0..65535 over the virtual desktop.
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        var nx = (int)Math.Round((p.X - vx) * 65535.0 / Math.Max(1, vw - 1));
        var ny = (int)Math.Round((p.Y - vy) * 65535.0 / Math.Max(1, vh - 1));
        Send(MouseMove | Absolute | VirtualDesk, nx, ny);
    }

    public static void Button(bool down) => Send(down ? LeftDown : LeftUp, 0, 0);

    private static void Send(uint flags, int x, int y)
    {
        var input = new INPUT { Type = InputMouse, Mouse = new MOUSEINPUT { Dx = x, Dy = y, Flags = flags } };
        if (SendInput(1, [input], Marshal.SizeOf<INPUT>()) != 1)
            throw new InvalidOperationException($"SendInput failed ({Marshal.GetLastWin32Error()})");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public MOUSEINPUT Mouse;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
