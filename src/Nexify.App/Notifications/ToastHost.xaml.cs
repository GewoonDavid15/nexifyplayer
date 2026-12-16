using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nexify.App.Services;

namespace Nexify.App.Notifications;

/// <summary>In-app toasts (spec 5). DataContext: <see cref="Nexify.Presentation.NotificationsViewModel"/>.</summary>
public partial class ToastHost : UserControl
{
    private static readonly Duration SlideDuration = new(TimeSpan.FromMilliseconds(150));
    private const double SlideOffset = 8;

    public ToastHost()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Fades and slides a new toast in, unless animations are off (the <c>Anim.Enabled</c> resource that
    /// also gates the page transitions follows the Windows setting); then it simply appears.
    /// </summary>
    private void OnToastLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement toast) return;
        if (toast.TryFindResource(ThemeService.AnimEnabledKey) is bool enabled && !enabled) return;

        toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, SlideDuration));
        if (toast.RenderTransform is TranslateTransform slide)
        {
            slide.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(SlideOffset, 0, SlideDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }
}
