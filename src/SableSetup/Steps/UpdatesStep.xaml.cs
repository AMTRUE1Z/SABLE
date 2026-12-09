using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SableSetup.Models;

namespace SableSetup.Steps;

public partial class UpdatesStep : UserControl
{
    string _channel = "stable";

    public event EventHandler? ContinueRequested;

    public UpdatesStep()
    {
        InitializeComponent();
        VersionLine.Text = "Installed: " + AppRelease.Version;
        StatusLine.Text = "Sable " + AppRelease.Version;
        Paint();
    }

    public UpdatesConfig Updates => new()
    {
        Automatic = AutoBox.IsChecked == true,
        Channel = _channel,
        CurrentVersion = AppRelease.Version,
        FeedConnected = false
    };

    void Paint()
    {
        PaintCard(StableCard, _channel == "stable");
        PaintCard(PreviewCard, _channel == "preview");
    }

    static void PaintCard(Border card, bool selected)
    {
        if (selected)
        {
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0xE2, 0xD6));
            card.BorderThickness = new Thickness(1);
            card.Background = new SolidColorBrush(Color.FromRgb(0x24, 0x23, 0x1E));
        }
        else
        {
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x38, 0x32));
            card.BorderThickness = new Thickness(1);
            card.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x19, 0x16));
        }
    }

    void Stable_Click(object sender, MouseButtonEventArgs e)
    {
        _channel = "stable";
        Paint();
    }

    void Preview_Click(object sender, MouseButtonEventArgs e)
    {
        _channel = "preview";
        Paint();
    }

    void Check_Click(object sender, RoutedEventArgs e)
    {
        var mode = AutoBox.IsChecked == true ? "automatic updates on" : "manual updates";
        var channel = _channel == "preview" ? "preview" : "stable";
        StatusLine.Text = $"Sable {AppRelease.Version} · {mode} · {channel} channel. No release feed is connected yet.";
    }

    void Continue_Click(object sender, RoutedEventArgs e) => ContinueRequested?.Invoke(this, EventArgs.Empty);
}
