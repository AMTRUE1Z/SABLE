using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SableSetup.Steps;

public partial class DoneStep : UserControl
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    int _remaining = 5;
    bool _started;

    public event EventHandler? CloseRequested;

    public DoneStep()
    {
        InitializeComponent();
        _timer.Tick += (_, _) =>
        {
            _remaining--;
            if (_remaining <= 0)
            {
                _timer.Stop();
                CloseRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            Countdown.Text = $"Opening Sable in {_remaining}s...";
        };
    }

    public void StartCountdown()
    {
        if (_started)
            return;
        _started = true;
        _remaining = 5;
            Countdown.Text = "Opening Sable in 5s...";
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        Mark.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.86, 0.86);
        Mark.RenderTransform = scale;
        Mark.Opacity = 0;
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
        Mark.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360)));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });
    }

    void Close_Click(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
