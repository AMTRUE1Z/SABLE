using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SableSetup.Interop;
using SableSetup.Models;
using SableSetup.Services;
using SableSetup.Steps;

namespace SableSetup;

public partial class MainWindow : Window
{
    readonly WelcomeStep _welcome = new();
    readonly VoiceStep _voice = new();
    readonly UpdatesStep _updates = new();
    readonly DoneStep _done = new();
    readonly CancellationTokenSource _lifetime = new();
    readonly VoiceSpeaker _voiceSpeaker = new();

    int _index = -1;
    bool _transitioning;
    bool _closing;
    TierAssessment? _assessment;

    public MainWindow()
    {
        InitializeComponent();
        _welcome.ContinueRequested += (_, _) => _ = ShowStepAsync(1);
        _voice.ContinueRequested += (_, _) => _ = ShowStepAsync(2);
        _voice.DiagnosticsRequested += async (_, _) => await RunDiagnosticsAsync();
        _updates.ContinueRequested += async (_, _) => await FinishAsync();
        _done.CloseRequested += (_, _) => ExitNow();
        Loaded += (_, _) => _ = ShowStepAsync(0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowChrome.HideSystemBorder(this);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _lifetime.Cancel();
        _done.Stop();
        _voiceSpeaker.Dispose();
        base.OnClosing(e);
    }

    async Task ShowStepAsync(int index)
    {
        if (_transitioning || _index == index)
            return;

        var next = StepAt(index);
        if (Host.Content is not FrameworkElement current)
        {
            Host.Content = next;
            _index = index;
            return;
        }

        _transitioning = true;
        Host.IsHitTestVisible = false;
        try
        {
            current.BeginAnimation(OpacityProperty, null);
            current.BeginAnimation(OpacityProperty, new DoubleAnimation(current.Opacity, 0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });
            var slideOut = current.RenderTransform as TranslateTransform ?? new TranslateTransform();
            current.RenderTransform = slideOut;
            slideOut.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -28, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });
            await Task.Delay(170);

            next.BeginAnimation(OpacityProperty, null);
            next.Opacity = 0;
            var slideIn = new TranslateTransform(36, 0);
            next.RenderTransform = slideIn;
            Host.Content = next;
            var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
            next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
            slideIn.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36, 0, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
            });
            await Task.Delay(430);
            next.BeginAnimation(OpacityProperty, null);
            next.Opacity = 1;
            slideIn.BeginAnimation(TranslateTransform.XProperty, null);
            slideIn.X = 0;
            _index = index;
        }
        finally
        {
            _transitioning = false;
            Host.IsHitTestVisible = true;
        }
    }

    FrameworkElement StepAt(int index) => index switch
    {
        0 => _welcome,
        1 => _voice,
        2 => _updates,
        _ => _done
    };

    async Task RunDiagnosticsAsync()
    {
        if (_voice.IsBusy)
            return;
        _voice.SetBusy(true, "Reading CPU, memory, and GPU…");
        try
        {
            var hardware = await Task.Run(HardwareProbe.Capture, _lifetime.Token);
            _voice.ShowChip(HardwareProbe.ChipText(hardware));
            _voice.SetBusy(true, "Benchmarking compute versus footprint…");
            var benchmark = await ComputeBenchmark.RunAsync(TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(1.0), _lifetime.Token);
            _assessment = TierAdvisor.Score(hardware, benchmark);
            _voice.ApplyAssessment(_assessment);
            var tier = _assessment.Recommended;
            var spoken = _voiceSpeaker.SpeakTier(tier, $"Diagnostics complete. {TierIds.DisplayName(tier)} is the voice for this PC.");
            SetupStore.Log($"diagnostics recommended {TierIds.ToId(tier)} gpu={hardware.GpuName} spoke={spoken}");
            if (!spoken)
                _voice.ShowChip(HardwareProbe.ChipText(hardware) + " · no Windows voice is installed");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            SetupStore.Log(ex.ToString());
            _voice.SetBusy(false, "Diagnostics could not finish. You can still pick a tier.");
        }
    }

    async Task FinishAsync()
    {
        if (_transitioning || _voice.IsBusy)
            return;

        try
        {
            var config = SetupStore.Build(
                _voice.SelectedTier,
                _assessment,
                _voice.TierOverridden,
                null,
                updates: _updates.Updates);
            await Task.Run(() => SetupStore.Save(config));
        }
        catch (Exception ex)
        {
            SetupStore.Log(ex.ToString());
            MessageBox.Show("Sable could not save the setup profile.\n" + ex.Message, "Sable Setup");
            return;
        }

        await ShowStepAsync(3);
        _done.StartCountdown();
    }

    void ExitNow()
    {
        if (_closing)
            return;
        _closing = true;
        _done.Stop();
        var shell = new ShellWindow();
        Application.Current.MainWindow = shell;
        shell.Show();
        Close();
    }
}
