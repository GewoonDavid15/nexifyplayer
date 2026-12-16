using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Nexify.App.Pages;
using Nexify.App.Services;
using Nexify.Presentation;
using NavPage = Nexify.Presentation.Page;

namespace Nexify.App.Shell;

/// <summary>
/// The shell (spec 3.3/3.4): custom title bar, sidebar navigation, page area and the transport-bar row.
/// Pages are created once and kept in the tree, so their state (and the video surface) survives navigation.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly Duration TransitionDuration = new(TimeSpan.FromMilliseconds(150));
    private const double TransitionOffset = 8;

    private readonly ShellViewModel _shell;
    private readonly IThemeService _theme;
    private readonly PlayerViewModel _player;
    private readonly HomeViewModel _home;
    private readonly SettingsViewModel _settings;
    private readonly Func<IReadOnlyList<string>, Task> _openPaths;
    private readonly WindowChromeHelper _chrome;
    private readonly DispatcherTimer _dragEndTimer;
    private readonly Dictionary<NavPage, FrameworkElement> _pages = [];
    private FrameworkElement? _activePage;

    /// <param name="openPaths">Opens dropped files and folders (MediaOpener).</param>
    public MainWindow(
        ShellViewModel shell,
        IThemeService theme,
        PlayerViewModel player,
        NotificationsViewModel notifications,
        HomeViewModel home,
        SettingsViewModel settings,
        Func<IReadOnlyList<string>, Task> openPaths)
    {
        _shell = shell;
        _theme = theme;
        _player = player;
        _home = home;
        _settings = settings;
        _openPaths = openPaths;
        InitializeComponent();
        InitializeShortcuts();

        // Drag and drop of files and folders anywhere on the window (the Home drop zone lights up meanwhile).
        // DragLeave also fires when moving between child elements, so the highlight ends only when no DragOver follows.
        _dragEndTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Normal, (_, _) => SetDropHighlight(false), Dispatcher);
        _dragEndTimer.Stop();
        AllowDrop = true;
        DragEnter += OnFileDragOver;
        DragOver += OnFileDragOver;
        DragLeave += (_, _) => _dragEndTimer.Start();
        Drop += OnFileDrop;
        DataContext = shell;
        Transport.DataContext = player;
        Transport.QueueRequested += (_, _) => _shell.NavigateCommand.Execute(NavPage.NowPlaying);
        Toasts.DataContext = notifications;
        foreach (var page in Enum.GetValues<NavPage>())
        {
            GetPage(page);
        }

        _chrome = new WindowChromeHelper(this, TitleBarPanel.MaximizeButton);

        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => OnSizeOrStateChanged();
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
            {
                LastNonMinimizedState = WindowState;
            }

            OnSizeOrStateChanged();
        };
        Closed += OnClosed;
        _theme.EffectiveThemeChanged += OnEffectiveThemeChanged;
        _shell.PropertyChanged += OnShellPropertyChanged;

        _shell.UpdateForWidth(Width);
        Loaded += (_, _) => LastNonMinimizedState = WindowState == WindowState.Minimized ? LastNonMinimizedState : WindowState;
        ShowPage(_shell.CurrentPage, animate: false);
    }

    /// <summary>Normal or Maximized: the state to restore when the window is closed while minimized.</summary>
    public WindowState LastNonMinimizedState { get; private set; } = WindowState.Normal;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // ThemeService raises no event for its first Apply, so read the current state once here.
        _chrome.SetDarkMode(_theme.IsDarkEffective);
        OnSizeOrStateChanged();
    }

    private void OnEffectiveThemeChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.CheckAccess())
        {
            _chrome.SetDarkMode(_theme.IsDarkEffective);
        }
        else
        {
            Dispatcher.BeginInvoke(() => _chrome.SetDarkMode(_theme.IsDarkEffective));
        }
    }

    private void OnSizeOrStateChanged()
    {
        _shell.UpdateForWidth(ActualWidth > 0 ? ActualWidth : Width);
        Root.Margin = _chrome.GetMaximizedOverhang();
    }

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.CurrentPage))
        {
            ShowPage(_shell.CurrentPage, animate: true);
        }
    }

    private void ShowPage(NavPage page, bool animate)
    {
        var view = GetPage(page);
        if (ReferenceEquals(_activePage, view))
        {
            return;
        }

        _activePage = view;
        foreach (var other in _pages.Values)
        {
            other.Visibility = ReferenceEquals(other, view) ? Visibility.Visible : Visibility.Hidden;
        }

        if (!animate || !AnimationsEnabled)
        {
            PageHost.BeginAnimation(OpacityProperty, null);
            PageTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            PageHost.Opacity = 1;
            PageTranslate.Y = 0;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TransitionDuration) { EasingFunction = ease });
        PageTranslate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(TransitionOffset, 0, TransitionDuration) { EasingFunction = ease });
    }

    private bool AnimationsEnabled => TryFindResource(ThemeService.AnimEnabledKey) is not bool enabled || enabled;

    private FrameworkElement GetPage(NavPage page)
    {
        if (!_pages.TryGetValue(page, out var view))
        {
            view = page switch
            {
                NavPage.Home => new HomePage { DataContext = _home },
                NavPage.NowPlaying => new NowPlayingPage { DataContext = _player },
                NavPage.Settings => new SettingsPage { DataContext = _settings },
                _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
            };
            view.Visibility = Visibility.Hidden;
            _pages[page] = view;
            PageHost.Children.Add(view);
        }

        return view;
    }

    // ------------------------------------------------------------------ keyboard shortcuts (spec 3.6)

    /// <summary>Ctrl+O, Ctrl+Shift+O and Ctrl+, as window input bindings; the player keys are handled in <see cref="OnPreviewKeyDown"/>.</summary>
    private void InitializeShortcuts()
    {
        InputBindings.Add(new KeyBinding(_home.OpenFilesCommand, Key.O, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(_home.OpenFolderCommand, Key.O, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(_shell.NavigateCommand, Key.OemComma, ModifierKeys.Control) { CommandParameter = NavPage.Settings });
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>
    /// Space, arrows, M, N and P (no modifiers). Handled in the preview (tunnelling) phase so they also work while a
    /// button has focus (Space would otherwise click the focused button). Not while a text field has focus (spec 3.6),
    /// inside an open menu or drop-down, on a form control that needs these keys itself (radio buttons, sliders and
    /// combo boxes on the settings page), and the arrows not on a list, where they move the selection.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is not (Key.Space or Key.Left or Key.Right or Key.Up or Key.Down or Key.M or Key.N or Key.P)) return;
        if (!ShortcutsAllowed(Keyboard.FocusedElement as DependencyObject, key)) return;

        if (!_player.IsReady)
        {
            // Playback is disabled until LibVLC has loaded; still swallow the key so it does not click a focused button.
            e.Handled = true;
            return;
        }

        switch (key)
        {
            case Key.Space when !e.IsRepeat: _player.PlayPauseCommand.Execute(null); break;
            case Key.Left: _player.SeekRelativeCommand.Execute(-1); break;
            case Key.Right: _player.SeekRelativeCommand.Execute(1); break;
            case Key.Up: _player.VolumeStepCommand.Execute(5); break;
            case Key.Down: _player.VolumeStepCommand.Execute(-5); break;
            case Key.M when !e.IsRepeat: _player.ToggleMuteCommand.Execute(null); break;
            case Key.N when !e.IsRepeat: _player.NextCommand.Execute(null); break;
            case Key.P when !e.IsRepeat: _player.PreviousCommand.Execute(null); break;
        }

        e.Handled = true;
    }

    /// <summary>False while <paramref name="focused"/> needs <paramref name="key"/> itself (see <see cref="ShortcutPolicy"/>).</summary>
    internal static bool ShortcutsAllowed(DependencyObject? focused, Key key)
    {
        var kind = key switch
        {
            Key.Space => ShortcutKey.Space,
            Key.Left or Key.Right or Key.Up or Key.Down => ShortcutKey.Arrow,
            _ => ShortcutKey.Letter,
        };
        return ShortcutPolicy.IsAllowed(Classify(focused), kind);
    }

    private static FocusedControl Classify(DependencyObject? focused) => focused switch
    {
        TextBoxBase or PasswordBox => FocusedControl.TextInput, // includes the text box of an editable ComboBox
        ComboBox { IsEditable: true } => FocusedControl.TextInput,
        ComboBox { IsDropDownOpen: true } or ComboBoxItem or MenuItem => FocusedControl.Menu,
        RadioButton or Slider or ComboBox => FocusedControl.FormControl,
        ListBox or ListBoxItem => FocusedControl.List, // includes ListView and its items
        _ => FocusedControl.Other,
    };

    // ------------------------------------------------------------------ drag and drop

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (e.Handled) return; // e.g. reordering inside the queue
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
        _dragEndTimer.Stop();
        SetDropHighlight(true);
    }

    private async void OnFileDrop(object sender, DragEventArgs e)
    {
        _dragEndTimer.Stop();
        SetDropHighlight(false);
        if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
        e.Handled = true;
        Activate();
        await _openPaths(paths);
    }

    private void SetDropHighlight(bool on)
    {
        _dragEndTimer.Stop();
        if (GetPage(NavPage.Home) is HomePage home) home.IsDropTarget = on;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _dragEndTimer.Stop();
        _theme.EffectiveThemeChanged -= OnEffectiveThemeChanged;
        _shell.PropertyChanged -= OnShellPropertyChanged;
        _chrome.Dispose();
    }
}
