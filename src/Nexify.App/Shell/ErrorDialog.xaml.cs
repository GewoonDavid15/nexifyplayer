using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nexify.App.Localization;

namespace Nexify.App.Shell;

/// <summary>
/// Error window in the house style (spec 5): title, explanation, optional advice, "Open log folder" and "Close".
/// Texts are localization keys and follow a language switch while open.
/// </summary>
public partial class ErrorDialog : Window
{
    private readonly Action _openLogFolder;

    public ErrorDialog(string titleKey, string messageKey, string? hintKey, Action openLogFolder)
    {
        _openLogFolder = openLogFolder ?? throw new ArgumentNullException(nameof(openLogFolder));
        InitializeComponent();
        Bind(TitleText, titleKey);
        Bind(MessageText, messageKey);
        if (hintKey is not null)
        {
            Bind(HintText, hintKey);
            HintText.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// Shows the dialog modally, centred on <paramref name="owner"/> when that window is visible, otherwise on the screen.
    /// </summary>
    public static void ShowModal(Window? owner, string titleKey, string messageKey, string? hintKey, Action openLogFolder)
    {
        var dialog = new ErrorDialog(titleKey, messageKey, hintKey, openLogFolder);
        if (owner is { IsVisible: true } && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowInTaskbar = true;
        }

        dialog.ShowDialog();
    }

    private static void Bind(TextBlock target, string key)
        => target.SetBinding(TextBlock.TextProperty, new LocExtension(key).ProvideBinding());

    private void OnDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button) DragMove();
    }

    private void OnOpenLogFolder(object sender, RoutedEventArgs e) => _openLogFolder();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
