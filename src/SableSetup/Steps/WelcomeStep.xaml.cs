using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SableSetup.Steps;

public partial class WelcomeStep : UserControl
{
    public event EventHandler? ContinueRequested;

    public WelcomeStep()
    {
        InitializeComponent();
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Emblem.Opacity = 0;
        Emblem.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.94, 0.94);
        Emblem.RenderTransform = scale;

        var scaleX = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease };
        var scaleY = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease };
        scaleX.Completed += (_, _) => StartBreath(scale);
        Emblem.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);

        Rise(Line1, 280);
        Rise(Line2, 420);
    }

    static void StartBreath(ScaleTransform scale)
    {
        var breath = new DoubleAnimation(1, 1.04, TimeSpan.FromMilliseconds(1700))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, breath);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, breath);
    }

    static void Rise(UIElement element, int delayMs)
    {
        element.Opacity = 0;
        var move = new TranslateTransform(0, 10);
        element.RenderTransform = move;
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(520))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = ease
        });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(520))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = ease
        });
    }

    void Continue_Click(object sender, RoutedEventArgs e) => ContinueRequested?.Invoke(this, EventArgs.Empty);
}
