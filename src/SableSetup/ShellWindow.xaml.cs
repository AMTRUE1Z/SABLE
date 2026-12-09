using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SableSetup.Interop;
using SableSetup.Models;
using SableSetup.Services;
using SableSetup.Steps;

namespace SableSetup;

public partial class ShellWindow : Window
{
    readonly ChatStep _chat = new();
    readonly SettingsStep _settings = new();
    readonly PluginsStep _plugins = new();
    readonly ModelsStep _models = new();
    readonly DeepSeekBridge _bridge = new();
    readonly PushToTalk _pushToTalk = new();
    readonly VoiceSpeaker _speaker = new();
    readonly TrayHost _tray;
    bool _quit;
    bool _toldTray;

    public ShellWindow()
    {
        InitializeComponent();
        _tray = new TrayHost(ShowFromTray, Quit);
        _settings.AttachPushToTalk(_pushToTalk);
        _chat.Ask = AskModel;
        _chat.Speak = SpeakReply;
        _models.BindBridge(_bridge);
        _settings.Changed += (_, _) => Persist();
        _settings.DeleteRequested += (_, _) => ResetToSetup();
        _settings.CheckUpdatesRequested += async (_, _) => await CheckForUpdates();
        _plugins.Changed += (_, _) => Persist();
        _models.Changed += async (_, _) =>
        {
            Persist();
            await _bridge.EnsureAsync(_models.Models);
        };
        LoadProfile();
        _pushToTalk.VirtualKey = _settings.PushToTalkKey;
        _pushToTalk.Start();
        ShowChat();
        Loaded += async (_, _) => await _bridge.EnsureAsync(_models.Models);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowChrome.HideSystemBorder(this);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_quit)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _bridge.Stop();
        _pushToTalk.Dispose();
        _speaker.Dispose();
        _tray.Dispose();
        base.OnClosing(e);
    }

    void LoadProfile()
    {
        var config = SetupStore.TryLoad() ?? new Models.SetupConfig();
        _settings.Apply(config.Preferences);
        _settings.ApplyKeybind(config.Keybinds?.PushToTalkVirtualKey ?? 0xA3);
        _plugins.Apply(config.Plugins);
        _settings.ApplyRepo(config.Updates?.GitHubRepo ?? "");
        if (string.IsNullOrWhiteSpace(config.Models.LocalProxyKey))
        {
            config.Models.LocalProxyKey = Guid.NewGuid().ToString("N");
            SetupStore.Save(config);
        }

        _models.Apply(config.Models);
    }

    void Persist()
    {
        var config = SetupStore.TryLoad() ?? new Models.SetupConfig();
        config.Preferences = _settings.Preferences;
        config.Keybinds ??= new Models.KeybindsConfig();
        config.Keybinds.PushToTalkVirtualKey = _settings.PushToTalkKey;
        config.Plugins = _plugins.Plugins;
        config.Updates ??= new UpdatesConfig();
        config.Updates.GitHubRepo = _settings.GitHubRepo;
        config.Models = _models.Models;
        SetupStore.Save(config);
    }

    void ShowChat() => Show(Page.Chat);
    void ShowSettings() => Show(Page.Settings);
    void ShowPlugins() => Show(Page.Plugins);
    void ShowModels() => Show(Page.Models);

    enum Page { Chat, Settings, Plugins, Models }

    void Show(Page page)
    {
        PanelHost.Content = page switch
        {
            Page.Settings => _settings,
            Page.Plugins => _plugins,
            Page.Models => _models,
            _ => _chat
        };
        PaintButton(ChatNav, page == Page.Chat);
        PaintButton(SettingsNav, page == Page.Settings);
        PaintButton(PluginsNav, page == Page.Plugins);
        PaintButton(ModelsNav, page == Page.Models);
    }

    async Task<string> AskModel(string text, IReadOnlyList<(string Role, string Content)> history, CancellationToken cancellationToken)
    {
        var models = _models.Models;
        if (models.Chat.Provider == "deepseek-web")
            await _bridge.EnsureAsync(models);
        return await ModelChat.SendAsync(models, models.Chat, history, cancellationToken);
    }

    void SpeakReply(string reply)
    {
        var tier = TierIds.Parse(SetupStore.TryLoad()?.ChatterboxTier);
        _speaker.SpeakTier(tier, reply.Length > 480 ? reply[..480] : reply);
    }

    static void PaintButton(System.Windows.Controls.Button button, bool selected)
    {
        if (selected)
        {
            button.Background = new SolidColorBrush(Color.FromRgb(0x24, 0x23, 0x1E));
            button.Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE2, 0xD6));
        }
        else
        {
            button.Background = Brushes.Transparent;
            button.Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x86, 0x7C));
        }
    }

    void HideToTray()
    {
        ShowInTaskbar = false;
        Hide();
        WindowState = WindowState.Normal;
        if (_toldTray)
            return;
        _toldTray = true;
        _tray.NotifyHidden();
    }

    void ShowFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    void Quit()
    {
        Dispatcher.Invoke(() =>
        {
            _quit = true;
            Close();
        });
    }

    void ResetToSetup()
    {
        _bridge.Stop();
        _pushToTalk.Dispose();
        SetupStore.DeleteProfileData();
        var setup = new MainWindow();
        Application.Current.MainWindow = setup;
        setup.Show();
        _quit = true;
        Close();
    }

    async Task CheckForUpdates()
    {
        var repo = _settings.GitHubRepo;
        if (string.IsNullOrWhiteSpace(repo))
        {
            _settings.SetUpdateStatus("Set the GitHub repo as owner/name. The release asset must be named Sable-win-x64.zip.");
            return;
        }

        try
        {
            _settings.SetUpdateStatus("Checking releases…");
            var channel = SetupStore.TryLoad()?.Updates?.Channel ?? "stable";
            var offer = await AppUpdate.CheckAsync(repo, channel, CancellationToken.None);
            if (offer == null)
            {
                _settings.SetUpdateStatus($"Sable {AppRelease.Version} matches the latest {channel} release.");
                return;
            }

            if (!AppUpdate.IsInstalledCopy)
            {
                _settings.SetUpdateStatus($"{offer.Version} is published. Install that zip with Sable-Setup.exe.");
                return;
            }

            var answer = MessageBox.Show($"Install Sable {offer.Version} and restart?", "Sable", MessageBoxButton.OKCancel, MessageBoxImage.Information);
            if (answer != MessageBoxResult.OK)
            {
                _settings.SetUpdateStatus($"{offer.Version} is available.");
                return;
            }

            _settings.SetUpdateStatus("Downloading…");
            var zip = await AppUpdate.DownloadAsync(offer, CancellationToken.None);
            AppUpdate.Apply(zip);
            _quit = true;
            Close();
        }
        catch (Exception ex)
        {
            _settings.SetUpdateStatus(ex.Message);
        }
    }

    void Chat_Click(object sender, RoutedEventArgs e) => ShowChat();
    void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();
    void Plugins_Click(object sender, RoutedEventArgs e) => ShowPlugins();
    void Models_Click(object sender, RoutedEventArgs e) => ShowModels();
    void Minimize_Click(object sender, RoutedEventArgs e) => HideToTray();

    void Drag_OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }
}
