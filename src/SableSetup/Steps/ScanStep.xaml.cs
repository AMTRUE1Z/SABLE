using System.Windows;
using System.Windows.Controls;
using SableSetup.Models;

namespace SableSetup.Steps;

public partial class ScanStep : UserControl
{
    double _percent;

    public event EventHandler? ScanRequested;
    public event EventHandler? ContinueRequested;

    public bool IsBusy { get; private set; }

    public ScanCategories SelectedCategories
    {
        get
        {
            var categories = ScanCategories.None;
            if (SteamBox.IsChecked == true) categories |= ScanCategories.Steam;
            if (AppsBox.IsChecked == true) categories |= ScanCategories.Apps;
            if (ToolsBox.IsChecked == true) categories |= ScanCategories.Toolchain;
            if (DevicesBox.IsChecked == true) categories |= ScanCategories.AudioDisplay;
            return categories;
        }
    }

    public ScanStep()
    {
        InitializeComponent();
    }

    public void SetBusy(bool busy)
    {
        IsBusy = busy;
        ScanButton.IsEnabled = !busy;
        ContinueButton.IsEnabled = !busy;
        SteamBox.IsEnabled = !busy;
        AppsBox.IsEnabled = !busy;
        ToolsBox.IsEnabled = !busy;
        DevicesBox.IsEnabled = !busy;
        ScanButton.Content = busy ? "Scanning…" : "Scan PC";
    }

    public void ShowProgress(ScanProgress progress)
    {
        _percent = progress.Percent;
        PercentLabel.Text = $"{Math.Round(progress.Percent)}%";
        IndexedLabel.Text = $"Indexed: {progress.SteamGames} Steam Games · {progress.Apps} Apps · {progress.Repos} Git Repositories";
        DetailLabel.Text = progress.Detail;
        UpdateBar();
    }

    public void ShowSummary(ScanSummary summary)
    {
        _percent = 100;
        PercentLabel.Text = "100%";
        IndexedLabel.Text = $"Indexed: {summary.SteamGames} Steam Games · {summary.Apps} Apps · {summary.Repos} Git Repositories";
        DetailLabel.Text = summary.Warnings.Count == 0
            ? $"{summary.Tools} tools · {summary.AudioDevices} audio endpoints · {summary.Displays} displays"
            : string.Join(" · ", summary.Warnings);
        UpdateBar();
    }

    public void ShowError(string message)
    {
        DetailLabel.Text = message;
    }

    void UpdateBar()
    {
        BarFill.Width = Math.Max(0, BarTrack.ActualWidth * _percent / 100d);
    }

    void BarTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateBar();
    void Scan_Click(object sender, RoutedEventArgs e) => ScanRequested?.Invoke(this, EventArgs.Empty);
    void Continue_Click(object sender, RoutedEventArgs e) => ContinueRequested?.Invoke(this, EventArgs.Empty);
}
