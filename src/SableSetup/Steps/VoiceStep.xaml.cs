using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SableSetup.Models;

namespace SableSetup.Steps;

public partial class VoiceStep : UserControl
{
    readonly record struct CardView(Border Card, Border BadgeHost, TextBlock Metric, TextBlock Note);

    ChatterboxTier _selected = ChatterboxTier.Turbo;
    ChatterboxTier _recommended = ChatterboxTier.Turbo;
    bool _userChosen;
    TierAssessment? _assessment;
    CardView _nano;
    CardView _turbo;
    CardView _original;

    public event EventHandler? ContinueRequested;
    public event EventHandler? DiagnosticsRequested;

    public bool IsBusy { get; private set; }
    public ChatterboxTier SelectedTier => _selected;
    public bool TierOverridden => _assessment != null && _userChosen && _selected != _assessment.Recommended;

    public VoiceStep()
    {
        InitializeComponent();
        _nano = Build(NanoCard, "TIER 1 · Minimum", "Chatterbox-Nano", "110M params", "CPU-friendly", "~2% RAM | 0.3s");
        _turbo = Build(TurboCard, "TIER 2 · Balanced", "Chatterbox-Turbo", "350M params", "<200ms latency", "~12% VRAM | 0.1s");
        _original = Build(OriginalCard, "TIER 3 · Quality", "Chatterbox Original", "500M params", "Max expression", "~45% VRAM | 0.6s");
        ApplyChrome();
    }

    public void SetBusy(bool busy, string? status)
    {
        IsBusy = busy;
        DiagButton.IsEnabled = !busy;
        ContinueButton.IsEnabled = !busy;
        DiagButton.Content = busy ? "Measuring…" : "Run Diagnostics";
        if (!string.IsNullOrWhiteSpace(status))
            DiagLine.Text = status;
    }

    public void ShowChip(string chip) => DiagLine.Text = "Diagnostics: " + chip;

    public void ApplyAssessment(TierAssessment assessment)
    {
        _assessment = assessment;
        _recommended = assessment.Recommended;
        if (!_userChosen)
            _selected = assessment.Recommended;

        foreach (var estimate in assessment.Tiers)
        {
            var view = View(estimate.Tier);
            view.Metric.Text = estimate.MetricText;
            view.Note.Text = estimate.Note ?? "";
            view.Note.Visibility = estimate.Note == null ? Visibility.Collapsed : Visibility.Visible;
        }

        ShowChip(SableSetup.Services.HardwareProbe.ChipText(assessment.Hardware));
        ApplyChrome();
        SetBusy(false, null);
    }

    void Choose(ChatterboxTier tier)
    {
        if (IsBusy)
            return;
        if (_selected != tier)
            _userChosen = true;
        _selected = tier;
        ApplyChrome();
    }

    void ApplyChrome()
    {
        Paint(_nano, ChatterboxTier.Nano);
        Paint(_turbo, ChatterboxTier.Turbo);
        Paint(_original, ChatterboxTier.Original);
    }

    void Paint(CardView view, ChatterboxTier tier)
    {
        bool selected = _selected == tier;
        bool recommended = _recommended == tier;
        view.BadgeHost.Visibility = recommended ? Visibility.Visible : Visibility.Collapsed;
        var line = Color.FromRgb(0x3A, 0x38, 0x32);
        var bone = Color.FromRgb(0xE8, 0xE2, 0xD6);
        var fill = Color.FromRgb(0x1A, 0x19, 0x16);
        var raised = Color.FromRgb(0x24, 0x23, 0x1E);
        if (selected)
        {
            view.Card.BorderBrush = new SolidColorBrush(bone);
            view.Card.BorderThickness = new Thickness(1);
            view.Card.Background = new SolidColorBrush(raised);
        }
        else
        {
            view.Card.BorderBrush = new SolidColorBrush(line);
            view.Card.BorderThickness = new Thickness(1);
            view.Card.Background = new SolidColorBrush(fill);
        }
    }

    CardView View(ChatterboxTier tier) => tier switch
    {
        ChatterboxTier.Nano => _nano,
        ChatterboxTier.Original => _original,
        _ => _turbo
    };

    static CardView Build(Border card, string tier, string name, string parameters, string tagline, string metric)
    {
        var badge = new TextBlock
        {
            Text = "Suggested",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x86, 0x7C))
        };
        var badgeHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 8, 0, 0),
            Child = badge,
            Visibility = Visibility.Collapsed
        };

        var metricBlock = new TextBlock
        {
            Text = metric,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC2, 0xB6)),
            Margin = new Thickness(0, 10, 0, 0)
        };
        var note = new TextBlock
        {
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x6A, 0x62)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            Visibility = Visibility.Collapsed
        };
        var taglineBlock = new TextBlock
        {
            Text = tagline,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
            Margin = new Thickness(0, 2, 0, 0)
        };

        var panel = new Grid { MinHeight = 168 };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tierBlock = new TextBlock
        {
            Text = tier,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA))
        };
        var nameBlock = new TextBlock
        {
            Text = name,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7)),
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        var paramBlock = new TextBlock
        {
            Text = parameters,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
            Margin = new Thickness(0, 8, 0, 0)
        };

        Grid.SetRow(tierBlock, 0);
        Grid.SetRow(nameBlock, 1);
        Grid.SetRow(badgeHost, 2);
        Grid.SetRow(paramBlock, 4);
        Grid.SetRow(taglineBlock, 5);
        Grid.SetRow(metricBlock, 6);
        Grid.SetRow(note, 7);
        panel.Children.Add(tierBlock);
        panel.Children.Add(nameBlock);
        panel.Children.Add(badgeHost);
        panel.Children.Add(paramBlock);
        panel.Children.Add(taglineBlock);
        panel.Children.Add(metricBlock);
        panel.Children.Add(note);
        card.Child = panel;
        return new CardView(card, badgeHost, metricBlock, note);
    }

    void Nano_Click(object sender, MouseButtonEventArgs e) => Choose(ChatterboxTier.Nano);
    void Turbo_Click(object sender, MouseButtonEventArgs e) => Choose(ChatterboxTier.Turbo);
    void Original_Click(object sender, MouseButtonEventArgs e) => Choose(ChatterboxTier.Original);
    void Diag_Click(object sender, RoutedEventArgs e) => DiagnosticsRequested?.Invoke(this, EventArgs.Empty);
    void Continue_Click(object sender, RoutedEventArgs e) => ContinueRequested?.Invoke(this, EventArgs.Empty);
}
