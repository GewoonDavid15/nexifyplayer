using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using Nexify.App.Localization;
using Nexify.App.Services;
using Nexify.Core.Localization;
using Nexify.Core.Playback;
using Nexify.Core.Queue;
using Nexify.Core.Settings;
using Nexify.Infrastructure;
using Nexify.Infrastructure.Localization;
using Nexify.Infrastructure.Recent;
using Nexify.Infrastructure.Settings;
using Nexify.Playback;
using Nexify.Presentation;
using Serilog;

namespace Nexify.App;

/// <summary>
/// Composition root without a DI container: creates and owns every long-lived service and view model.
/// Built by <see cref="App.OnStartup"/> in the spec 4.1 order; disposed on exit.
/// </summary>
public sealed class AppServices : IDisposable
{
    private bool _disposed;

    private AppServices(
        string[] args,
        AppPaths paths,
        ILogger log,
        JsonSettingsService settings,
        JsonRecentFilesService recent,
        JsonLocalizationService localization,
        ThemeService theme,
        IUiDispatcher dispatcher,
        VlcPlaybackEngine engine,
        ShellViewModel shell,
        PlayQueue queue,
        NotificationsViewModel notifications,
        PlayerViewModel player,
        FileDialogService fileDialogs,
        MediaOpener opener,
        HomeViewModel home,
        SettingsViewModel settingsPage)
    {
        Args = args;
        Paths = paths;
        Log = log;
        Settings = settings;
        Recent = recent;
        Localization = localization;
        Theme = theme;
        Dispatcher = dispatcher;
        Engine = engine;
        Shell = shell;
        Queue = queue;
        Notifications = notifications;
        Player = player;
        FileDialogs = fileDialogs;
        Opener = opener;
        Home = home;
        SettingsPage = settingsPage;
    }

    /// <summary>Command-line arguments (file or folder paths, made absolute), opened once the engine is ready.</summary>
    public string[] Args { get; }

    public AppPaths Paths { get; }
    public ILogger Log { get; }
    public JsonSettingsService Settings { get; }
    public JsonRecentFilesService Recent { get; }
    public ILocalizationService Localization { get; }
    public ThemeService Theme { get; }
    public IUiDispatcher Dispatcher { get; }
    public IPlaybackEngine Engine { get; }
    public ShellViewModel Shell { get; }
    public PlayQueue Queue { get; }
    public NotificationsViewModel Notifications { get; }
    public PlayerViewModel Player { get; }
    public IFileDialogService FileDialogs { get; }
    public MediaOpener Opener { get; }
    public HomeViewModel Home { get; }
    public SettingsViewModel SettingsPage { get; }

    /// <summary>The third-party notices next to the executable (shown via "Third-party licenses").</summary>
    public static string LicensesFile => Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

    /// <summary>Completes when LibVLC has loaded (or failed to; see <see cref="IPlaybackEngine.InitializeAsync"/>).</summary>
    public Task EngineReady { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Spec 4.1 step 1-2: paths, logging, settings, recent files, language and theme, then the view models.
    /// If a step throws, whatever was already created is disposed (and the log flushed) before the exception propagates.
    /// </summary>
    public static AppServices Create(string[] args, Application app)
    {
        ILogger? log = null;
        JsonSettingsService? settings = null;
        ThemeService? theme = null;
        VlcPlaybackEngine? engine = null;
        try
        {
            var paths = AppPaths.Resolve();
            paths.EnsureCreated();
            log = Logging.Configure(paths);
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            log.Information("Nexify Player {Version} starting (data {DataDir})", version, paths.DataDir);

            settings = new JsonSettingsService(paths, log);
            settings.Load();
            var recent = new JsonRecentFilesService(paths, log);
            recent.Load();

            var localization = new JsonLocalizationService(Path.Combine(AppContext.BaseDirectory, "Languages"), log);
            localization.SetLanguage(LocalizationDefaults.ResolveInitial(settings.Current.Language, CultureInfo.CurrentUICulture));
            if (!string.Equals(settings.Current.Language, localization.CurrentCode, StringComparison.OrdinalIgnoreCase))
            {
                var code = localization.CurrentCode;
                settings.Update(s => s with { Language = code });
            }

            LocProxy.Initialize(localization);

            theme = new ThemeService(app.Resources, app.Dispatcher);
            theme.Apply(settings.Current.Theme);

            var dispatcher = new WpfDispatcher(app.Dispatcher);
            engine = new VlcPlaybackEngine(log);
            var shell = new ShellViewModel();
            var queue = new PlayQueue();
            var notifications = new NotificationsViewModel(dispatcher);
            var player = new PlayerViewModel(engine, queue, settings, recent, localization, notifications, dispatcher);
            var fileDialogs = new FileDialogService(localization, log);
            var opener = new MediaOpener(player, settings, notifications, localization);
            var home = new HomeViewModel(recent, opener, fileDialogs, dispatcher);
            var settingsPage = new SettingsViewModel(settings, theme, localization, fileDialogs, paths.LogDir, LicensesFile);

            var absoluteArgs = args.Select(ToAbsolutePath).OfType<string>().ToArray();
            return new AppServices(absoluteArgs, paths, log, settings, recent, localization, theme, dispatcher, engine, shell, queue,
                notifications, player, fileDialogs, opener, home, settingsPage);
        }
        catch (Exception ex)
        {
            var failedLog = log ?? Serilog.Log.Logger;
            failedLog.Fatal(ex, "Startup failed while creating the services");
            ShutdownSequence.Run(
                (step, error) => failedLog.Error(error, "Dispose {Step} failed", step),
                ("settings", () => settings?.Dispose()),
                ("theme", () => theme?.Dispose()),
                ("engine", () => engine?.Dispose()));
            throw;
        }
    }

    /// <summary>Starts loading LibVLC on a background thread without blocking the UI (spec 4.1 step 2).</summary>
    /// <param name="onFailed">Called on the UI thread when LibVLC could not be loaded.</param>
    public void StartEngine(Action onFailed)
    {
        EngineReady = StartEngineAsync(onFailed);
    }

    private async Task StartEngineAsync(Action onFailed)
    {
        await Player.InitializeEngineAsync().ConfigureAwait(false);
        Dispatcher.Post(() =>
        {
            if (!Engine.IsReady)
            {
                // Spec 5: the app stays open with playback disabled; opening files would only repeat the error.
                onFailed();
                return;
            }

            OpenStartupArguments();
        });
    }

    /// <summary>Spec 4.1 step 3: files and folders given on the command line open once the engine is ready.</summary>
    private void OpenStartupArguments()
    {
        if (Args.Length == 0)
        {
            return;
        }

        Log.Information("Opening {Count} path(s) from the command line", Args.Length);
        _ = OpenLoggedAsync(Args);
    }

    /// <summary>Opens paths through <see cref="MediaOpener"/>; an unexpected failure is logged and reported as a toast.</summary>
    public async Task OpenLoggedAsync(IReadOnlyList<string> paths)
    {
        try
        {
            await Opener.OpenPathsAsync(paths);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Opening {Count} path(s) failed", paths.Count);
            Notifications.Show(Localization["error.unexpected"], NotificationKind.Error);
        }
    }

    private static string? ToAbsolutePath(string arg)
    {
        if (string.IsNullOrWhiteSpace(arg)) return null;
        try
        {
            return Path.GetFullPath(arg);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return arg;
        }
    }

    /// <summary>Flushes settings, stops following the Windows theme, releases LibVLC and flushes the log.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Each step is isolated: a failing step is logged and never skips the later ones; the log is flushed last.
        ShutdownSequence.Run(
            (step, ex) => Log.Error(ex, "Dispose {Step} failed", step),
            ("log-start", () => Log.Information("Nexify Player shutting down")),
            ("settings flush", Settings.Flush),
            ("settings", Settings.Dispose),
            ("theme", Theme.Dispose),
            ("engine", Engine.Dispose));

        // Final step, always reached because ShutdownSequence never throws.
        Serilog.Log.CloseAndFlush();
    }
}
