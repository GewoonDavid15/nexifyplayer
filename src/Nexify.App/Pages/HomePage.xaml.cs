using System.Windows;
using System.Windows.Controls;

namespace Nexify.App.Pages;

/// <summary>Home page; DataContext is the HomeViewModel. The window handles file drops and sets <see cref="IsDropTarget"/>.</summary>
public partial class HomePage : UserControl
{
    public static readonly DependencyProperty IsDropTargetProperty = DependencyProperty.Register(
        nameof(IsDropTarget), typeof(bool), typeof(HomePage), new PropertyMetadata(false));

    public HomePage()
    {
        InitializeComponent();
    }

    /// <summary>True while files are dragged over the window: the drop zone lights up.</summary>
    public bool IsDropTarget
    {
        get => (bool)GetValue(IsDropTargetProperty);
        set => SetValue(IsDropTargetProperty, value);
    }
}
