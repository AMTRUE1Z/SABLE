using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SableSetup.Steps;

public partial class PttOverlay : Window
{
    const int GwlExStyle = -20;
    const int WsExTransparent = 0x20;
    const int WsExToolWindow = 0x80;
    const int WsExNoActivate = 0x08000000;

    bool _leaving;
    bool _meters;

    public PttOverlay()
    {
        InitializeComponent();
    }

    public void Present()
    {
        _leaving = false;
        PlaceOnPrimary();
        Cue.BeginAnimation(OpacityProperty, null);
        CueShift.BeginAnimation(TranslateTransform.YProperty, null);
        if (!IsVisible)
        {
            Cue.Opacity = 0;
            CueShift.Y = 16;
            Show();
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Cue.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        CueShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        });
        StartMeters();
    }

    public void Dismiss()
    {
        if (!IsVisible)
            return;
        _leaving = true;
        var fade = new DoubleAnimation(Cue.Opacity, 0, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fade.Completed += (_, _) =>
        {
            if (_leaving)
                Hide();
        };
        Cue.BeginAnimation(OpacityProperty, fade);
        CueShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(CueShift.Y, 12, TimeSpan.FromMilliseconds(140)));
    }

    void StartMeters()
    {
        if (_meters)
            return;
        _meters = true;
        Pulse(ScaleA, 0, 1);
        Pulse(ScaleB, 90, 0.55);
        Pulse(ScaleC, 160, 0.85);
    }

    static void Pulse(ScaleTransform scale, int delay, double peak)
    {
        var animation = new DoubleAnimation(0.3, peak, TimeSpan.FromMilliseconds(320))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GwlExStyle);
        var updated = new IntPtr(style.ToInt64() | WsExTransparent | WsExToolWindow | WsExNoActivate);
        SetWindowLongPtr(hwnd, GwlExStyle, updated);
    }

    public void PlaceOnPrimary()
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea
            ?? System.Windows.Forms.Screen.PrimaryScreen?.Bounds
            ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        var dpi = VisualTreeHelper.GetDpi(this);
        double width = area.Width / dpi.DpiScaleX;
        double bottom = (area.Top + area.Height) / dpi.DpiScaleY;
        double left = area.Left / dpi.DpiScaleX;
        Left = left + (width - Width) / 2;
        // The window is taller than the visible card so the slide does not clip the stroke.
        Top = bottom - Height - 4;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
