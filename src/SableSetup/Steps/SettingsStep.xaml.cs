using System.Windows;
using System.Windows.Controls;
using SableSetup.Models;
using SableSetup.Services;

namespace SableSetup.Steps;

public partial class SettingsStep : UserControl
{
    bool _suppress;
    PushToTalk? _pushToTalk;

    public event EventHandler? Changed;
    public event EventHandler? DeleteRequested;
    public event EventHandler? CheckUpdatesRequested;

    public string GitHubRepo => RepoBox.Text.Trim();

    public int PushToTalkKey { get; private set; } = 0xA3;

    public SettingsStep()
    {
        InitializeComponent();
        LaunchBox.Checked += OnChanged;
        LaunchBox.Unchecked += OnChanged;
        ConfirmBox.Checked += OnChanged;
        ConfirmBox.Unchecked += OnChanged;
        LocalBox.Checked += OnChanged;
        LocalBox.Unchecked += OnChanged;
    }

    public PreferencesConfig Preferences => new()
    {
        LaunchWithWindows = LaunchBox.IsChecked == true,
        ConfirmCommands = ConfirmBox.IsChecked == true,
        KeepTranscriptsLocal = LocalBox.IsChecked == true
    };

    public void Apply(PreferencesConfig preferences)
    {
        _suppress = true;
        LaunchBox.IsChecked = preferences.LaunchWithWindows;
        ConfirmBox.IsChecked = preferences.ConfirmCommands;
        LocalBox.IsChecked = preferences.KeepTranscriptsLocal;
        _suppress = false;
    }

    internal void AttachPushToTalk(PushToTalk pushToTalk) => _pushToTalk = pushToTalk;

    public void ApplyKeybind(int virtualKey)
    {
        PushToTalkKey = virtualKey == 0 ? 0xA3 : virtualKey;
        PttBind.Content = PushToTalk.Describe(PushToTalkKey);
    }

    public void ApplyRepo(string repo) => RepoBox.Text = repo;

    public void SetUpdateStatus(string text) => UpdateStatus.Text = text;

    void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (!_suppress)
            Changed?.Invoke(this, EventArgs.Empty);
        CheckUpdatesRequested?.Invoke(this, EventArgs.Empty);
    }

    void PttBind_Click(object sender, RoutedEventArgs e)
    {
        if (_pushToTalk == null)
            return;
        PttBind.Content = "Press a key";
        _pushToTalk.ArmRebind(virtualKey =>
        {
            if (virtualKey == 0x1B)
            {
                PttBind.Content = PushToTalk.Describe(PushToTalkKey);
                return;
            }

            PushToTalkKey = virtualKey;
            _pushToTalk.VirtualKey = virtualKey;
            PttBind.Content = PushToTalk.Describe(virtualKey);
            if (!_suppress)
                Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    void Delete_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Delete the Sable profile and run setup again?",
            "Sable",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (answer == MessageBoxResult.OK)
            DeleteRequested?.Invoke(this, EventArgs.Empty);
    }

    void OnChanged(object sender, RoutedEventArgs e)
    {
        if (!_suppress)
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
