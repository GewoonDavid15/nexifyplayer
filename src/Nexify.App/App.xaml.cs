using System.Globalization;
using System.IO;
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

    public App(string[] args)
    {
        _args = args;

        // Spec 5: global handlers, registered before anything else can fail.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>The composition root; null before <see cref="OnStartup"/>.</summary>
    public AppServices? Services => _services;

    /// <summary>
    /// Spec 4.1: logging, settings, language and theme, then show the window immediately; LibVLC loads in the background
    /// and command-line paths open once it is ready.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var services = AppServices.Create(_args, this);
            _services = services;

            var window = new MainWindow(services.Shell, services.Theme, services.Player, services.Notifications,
                services.Home, services.SettingsPage, services.OpenLoggedAsync);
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

            services.StartEngine(onFailed: () => ShowErrorDialog("error.vlcMissingTitle", "error.vlcMissing", "error.reinstallHint"));
        }
        catch (Exception ex)
        {
            OnStartupFailed(ex);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        _services = null;
        base.OnExit(e);
    }

    /// <summary>
    /// Startup could not complete: log it, show the error window if possible, release what was created
    /// (<see cref="AppServices.Dispose"/> runs the shutdown sequence and flushes the log) and exit.
    /// </summary>
    private void OnStartupFailed(Exception ex)
    {
        Log.Fatal(ex, "Startup failed");
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // closing a window must not end the app before cleanup below
        try
        {
            if (MainWindow is { } window)
            {
                MainWindow = null;
                window.Close();
            }

            EnsureLocalizationForDialog();
            ShowErrorDialog("error.unexpectedTitle", "error.unexpected", hintKey: null);
        }
        catch (Exception dialogError)
        {
            Log.Error(dialogError, "Could not show the startup error window");
        }

        var services = _services;
        _services = null;
        if (services is not null)
        {
            services.Dispose();
        }
        else
        {
            Log.CloseAndFlush();
        }

        Shutdown(1);
    }

    /// <summary>When startup failed before the language files were loaded, load them just for the error window.</summary>
    private static void EnsureLocalizationForDialog()
    {
        if (LocProxy.Instance.Service is not null) return;
        try
        {
            var localization = new JsonLocalizationService(Path.Combine(AppContext.BaseDirectory, "Languages"), Log.Logger);
            localization.SetLanguage(LocalizationDefaults.ResolveInitial(null, CultureInfo.CurrentUICulture));
            LocProxy.Initialize(localization);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Could not load the language files for the error window");
        }
    }

    // ------------------------------------------------------------------ global error handling (spec 5)

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled exception on the UI thread");
        e.Handled = true; // keep running where possible

        // One window at a time: a burst of errors (or an error while the window opens) only goes to the log.
        if (_showingErrorDialog) return;
        try
        {
            ShowErrorDialog("error.unexpectedTitle", "error.unexpected", hintKey: null);
        }
        catch (Exception dialogError)
        {
            Log.Error(dialogError, "Could not show the error window");
        }
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception (terminating: {Terminating})", e.IsTerminating);
        Log.CloseAndFlush();
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unobserved task exception");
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
        var logDir = _services?.Paths.LogDir ?? AppPaths.Resolve().LogDir;
        var dialogs = _services?.FileDialogs ?? new FileDialogService(LocProxy.Instance.Service ?? NullLocalization.Instance, Log.Logger);
        dialogs.OpenInExplorer(logDir);
    }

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

    /// <summary>Keys only; used when the language files could not be loaded at all.</summary>
    private sealed class NullLocalization : ILocalizationService
    {
        public static NullLocalization Instance { get; } = new();
        public IReadOnlyList<LanguageInfo> Available { get; } = [];
        public string CurrentCode => "en";
        public string this[string key] => key;

        public void SetLanguage(string code)
        {
        }

        public string Format(string key, params object[] args) => key;

        public event EventHandler? LanguageChanged
        {
            add { }
            remove { }
        }
    }
}
