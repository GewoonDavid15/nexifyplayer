using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Nexify.App.Localization;
using Nexify.App.Services;
using Nexify.App.Shell;
using Nexify.Core.Localization;
using Nexify.Infrastructure;
using Nexify.Infrastructure.Localization;
using Nexify.Presentation;
using Serilog;

namespace Nexify.App;

public partial class App : Application
{
    private readonly string[] _args;
    private AppServices? _services;
    private bool _showingErrorDialog;
    private bool _startupFailed;
    private bool _exiting;

    public App(string[] args)
    {
        _args = args;

        // Spec 5: global handlers, registered before anything else can fail.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>
    /// Spec 4.1: logging, settings, language and theme, then show the window immediately; LibVLC loads in the background
    /// and command-line paths open once it is ready.
    /// </summary>
    /// <remarks>
    /// This method only uses BCL, WPF and App types: the real work is in <see cref="StartupCore"/>, which the JIT
    /// compiles only when it is called. If an assembly it needs is missing (Nexify.Presentation, LibVLCSharp, ...),
    /// that call throws inside the try below instead of before it, and the failure is handled like any other.
    /// </remarks>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            StartupCore();
        }
        catch (Exception ex)
        {
            OnStartupFailed(ex);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartupCore()
    {
        var services = AppServices.Create(_args, this);
        _services = services;

        var window = new MainWindow(services.Shell, services.Theme, services.Player, services.Notifications,
            services.Home, services.SettingsPage, paths => services.Opener.OpenPathsAsync(paths));
        WindowPlacement.Apply(window, services.Settings.Current.Window);
        window.Closing += (_, _) => SaveWindowPlacement(window);
        MainWindow = window;
        window.Show();
        services.Log.Information("Main window shown");

        // Spec 4.4: an unreadable settings file was set aside and the defaults are in use.
        if (services.Settings.LoadedFromCorruptFile)
        {
            services.Notifications.Show(services.Localization["error.settingsReset"], NotificationKind.Error);
        }

        // Spec 5 / 4.4: the same for an unreadable recent files list (it starts empty).
        if (services.Recent.LoadedFromCorruptFile)
        {
            services.Notifications.Show(services.Localization["error.recentReset"], NotificationKind.Error);
        }

        services.StartEngine(onFailed: () => ShowErrorDialog("error.vlcMissingTitle", "error.vlcMissing", "error.reinstallHint"));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        if (_services is not null)
        {
            DisposeServices();
        }

        base.OnExit(e);
    }

    /// <summary>
    /// Startup could not complete: log it, show the error window, release what was created
    /// (<see cref="AppServices.Dispose"/> runs the shutdown sequence and flushes the log) and exit with code 1.
    /// </summary>
    /// <remarks>
    /// Like <see cref="OnStartup"/>, this must work when Nexify.Presentation, Nexify.Infrastructure or Nexify.Core cannot
    /// be loaded: every step that needs them is a separate non-inlined method in its own try, and the error window falls
    /// back to built-in English/Dutch text (<see cref="BuiltInTexts"/>) when the language files are not loaded.
    /// </remarks>
    private void OnStartupFailed(Exception ex)
    {
        if (_startupFailed)
        {
            // An error while the startup error window is open: the app is exiting anyway.
            TryLog(() => LogError(ex, "Unhandled exception after a failed startup"));
            return;
        }

        _startupFailed = true;
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // closing a window must not end the app before cleanup below
        TryLog(EnsureLogging);
        TryLog(() => LogFatal(ex, "Startup failed"));

        try
        {
            if (MainWindow is { } window)
            {
                MainWindow = null;
                window.Close();
            }
        }
        catch (Exception closeError)
        {
            TryLog(() => LogError(closeError, "Could not close the main window after a failed startup"));
        }

        try
        {
            EnsureLocalizationForDialog();
        }
        catch (Exception locError)
        {
            TryLog(() => LogError(locError, "Could not load the language files for the error window"));
        }

        try
        {
            ShowErrorDialog("error.unexpectedTitle", "error.unexpected", "error.reinstallHint");
        }
        catch (Exception dialogError)
        {
            TryLog(() => LogError(dialogError, "Could not show the startup error window"));
        }

        try
        {
            if (_services is not null)
            {
                DisposeServices();
            }
            else
            {
                CloseLog();
            }
        }
        catch (Exception disposeError)
        {
            Trace.WriteLine("Cleanup after a failed startup failed: " + disposeError);
        }

        Shutdown(1);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DisposeServices()
    {
        var services = _services;
        _services = null;
        services?.Dispose();
    }

    /// <summary>When startup failed before the language files were loaded, load them just for the error window.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void EnsureLocalizationForDialog()
    {
        if (LocProxy.Instance.HasService) return;
        var localization = new JsonLocalizationService(Path.Combine(AppContext.BaseDirectory, "Languages"), Log.Logger);
        localization.SetLanguage(LocalizationDefaults.ResolveInitial(null, CultureInfo.CurrentUICulture));
        LocProxy.Initialize(localization);
    }

    /// <summary>When startup failed before logging was set up (e.g. a missing assembly), set it up now so the failure is logged.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void EnsureLogging()
    {
        if (Log.Logger is Serilog.Core.Logger) return; // already configured by AppServices.Create
        var paths = AppPaths.Resolve();
        paths.EnsureCreated();
        Logging.Configure(paths);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LogFatal(Exception ex, string message) => Log.Fatal(ex, message);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LogError(Exception ex, string message) => Log.Error(ex, message);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CloseLog() => Log.CloseAndFlush();

    /// <summary>Logging must never turn a failure into a second one (e.g. when the logging assembly itself is missing).</summary>
    private static void TryLog(Action log)
    {
        try
        {
            log();
        }
        catch (Exception ex)
        {
            Trace.WriteLine("Logging failed: " + ex);
        }
    }

    // ------------------------------------------------------------------ global error handling (spec 5)

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true; // keep running where possible

        // Before the services exist (or after startup failed) the app cannot run: treat it as a failed startup.
        if (_services is null && !_exiting)
        {
            OnStartupFailed(e.Exception);
            return;
        }

        TryLog(() => LogError(e.Exception, "Unhandled exception on the UI thread"));

        // One window at a time: a burst of errors (or an error while the window opens) only goes to the log.
        if (_showingErrorDialog) return;
        try
        {
            ShowErrorDialog("error.unexpectedTitle", "error.unexpected", hintKey: null);
        }
        catch (Exception dialogError)
        {
            TryLog(() => LogError(dialogError, "Could not show the error window"));
        }
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        TryLog(() => Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception (terminating: {Terminating})", e.IsTerminating));
        TryLog(CloseLog);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        TryLog(() => Log.Error(e.Exception, "Unobserved task exception"));
        e.SetObserved();
    }

    /// <summary>Shows the house-style error window (modal) with "Open log folder".</summary>
    private void ShowErrorDialog(string titleKey, string messageKey, string? hintKey)
    {
        if (_showingErrorDialog) return;
        _showingErrorDialog = true;
        try
        {
            ErrorDialog.ShowModal(MainWindow, titleKey, messageKey, hintKey, OpenLogFolder);
        }
        finally
        {
            _showingErrorDialog = false;
        }
    }

    private void OpenLogFolder()
    {
        if (_services is not null)
        {
            OpenLogFolderWithServices();
            return;
        }

        // Startup failed: the services (and possibly the Nexify assemblies) are not available.
        var logDir = StartupLogDir();
        try
        {
            Directory.CreateDirectory(logDir);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { logDir }, UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            TryLog(() => LogError(ex, "Could not open the log folder"));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OpenLogFolderWithServices()
    {
        if (_services is { } services) services.FileDialogs.OpenInExplorer(services.Paths.LogDir);
    }

    /// <summary>The log folder via <see cref="AppPaths"/>; the same rule spelled out here when Nexify.Infrastructure is missing.</summary>
    private static string StartupLogDir()
    {
        try
        {
            return ResolveLogDir();
        }
        catch (Exception ex)
        {
            TryLog(() => LogError(ex, "Could not resolve the log folder"));
            var overrideDir = Environment.GetEnvironmentVariable("NEXIFY_DATA_DIR");
            return string.IsNullOrWhiteSpace(overrideDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexify Player", "logs")
                : Path.Combine(overrideDir, "logs");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ResolveLogDir() => AppPaths.Resolve().LogDir;

    /// <summary>Saves the placement; a failure is logged and never blocks closing the window.</summary>
    private void SaveWindowPlacement(MainWindow window)
    {
        if (_services is not { } services)
        {
            return;
        }

        ShutdownSequence.Run(
            (step, ex) => services.Log.Error(ex, "Saving {Step} failed", step),
            ("window placement", () =>
            {
                if (WindowPlacement.Capture(window, window.LastNonMinimizedState) is { } bounds)
                {
                    services.Settings.Update(s => s with { Window = bounds });
                }
            }));
    }
}
