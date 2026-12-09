using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SableSetup.Models;
using SableSetup.Services;

namespace SableSetup.Steps;

public partial class ModelsStep : UserControl
{
    bool _suppress = true;
    string _proxyKey = "";
    DeepSeekBridge? _bridge;

    public event EventHandler? Changed;

    public ModelsStep()
    {
        InitializeComponent();
        ChatToken.LostFocus += (_, _) => { SyncToken(ChatToken, CodingToken); Notify(); };
        CodingToken.LostFocus += (_, _) => { SyncToken(CodingToken, ChatToken); Notify(); };
        ChatBase.LostFocus += (_, _) => Notify();
        ChatKey.LostFocus += (_, _) => Notify();
        ChatModel.LostFocus += (_, _) => Notify();
        CodingBase.LostFocus += (_, _) => Notify();
        CodingKey.LostFocus += (_, _) => Notify();
        CodingModel.LostFocus += (_, _) => Notify();
        _suppress = false;
        ShowRoutes();
    }

    internal void BindBridge(DeepSeekBridge bridge)
    {
        _bridge = bridge;
        bridge.StatusChanged += status => Dispatcher.Invoke(() => BridgeStatus.Text = status);
        BridgeStatus.Text = bridge.Status;
    }

    public void Apply(ModelsConfig models)
    {
        _suppress = true;
        _proxyKey = string.IsNullOrWhiteSpace(models.LocalProxyKey) ? Guid.NewGuid().ToString("N") : models.LocalProxyKey;
        ChatToken.Text = models.DeepSeekWebToken;
        CodingToken.Text = models.DeepSeekWebToken;
        ApplyRoute(models.Chat, ChatProvider, ChatBase, ChatKey, ChatModel);
        ApplyRoute(models.Coding, CodingProvider, CodingBase, CodingKey, CodingModel);
        _suppress = false;
        ShowRoutes();
    }

    public ModelsConfig Models
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_proxyKey))
                _proxyKey = Guid.NewGuid().ToString("N");
            return new ModelsConfig
            {
                DeepSeekWebToken = WebToken(),
                LocalProxyKey = _proxyKey,
                WebPort = 8765,
                Chat = ReadRoute(ChatProvider, ChatBase, ChatKey, ChatModel, "deepseek-chat"),
                Coding = ReadRoute(CodingProvider, CodingBase, CodingKey, CodingModel, "deepseek-reasoner")
            };
        }
    }

    public void SetBridgeStatus(string status) => BridgeStatus.Text = status;

    static void ApplyRoute(ModelRoute route, ComboBox provider, TextBox baseUrl, TextBox key, TextBox model)
    {
        Select(provider, route.Provider);
        baseUrl.Text = route.BaseUrl;
        key.Text = route.ApiKey;
        model.Text = route.Model;
    }

    static ModelRoute ReadRoute(ComboBox provider, TextBox baseUrl, TextBox key, TextBox model, string fallbackModel) => new()
    {
        Provider = (provider.SelectedItem as ComboBoxItem)?.Tag as string ?? "deepseek-web",
        BaseUrl = baseUrl.Text.Trim(),
        ApiKey = key.Text.Trim(),
        Model = string.IsNullOrWhiteSpace(model.Text) ? fallbackModel : model.Text.Trim()
    };

    static void Select(ComboBox box, string provider)
    {
        foreach (ComboBoxItem item in box.Items)
        {
            if ((item.Tag as string) == provider)
            {
                box.SelectedItem = item;
                return;
            }
        }
    }

    void Route_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded)
            return;
        ShowRoutes();
        Notify();
    }

    void ShowRoutes()
    {
        ShowRoute(ChatProvider, ChatTokenLabel, ChatToken, ChatTokenHint, ChatBaseLabel, ChatBase, ChatKeyLabel, ChatKey);
        ShowRoute(CodingProvider, CodingTokenLabel, CodingToken, CodingTokenHint, CodingBaseLabel, CodingBase, CodingKeyLabel, CodingKey);
    }

    static void ShowRoute(
        ComboBox provider,
        TextBlock tokenLabel,
        TextBox token,
        TextBlock tokenHint,
        TextBlock baseLabel,
        TextBox baseUrl,
        TextBlock keyLabel,
        TextBox key)
    {
        var kind = (provider.SelectedItem as ComboBoxItem)?.Tag as string ?? "deepseek-web";
        var web = kind == "deepseek-web";
        var custom = kind == "openai-v1";
        SetVisible(tokenLabel, web);
        SetVisible(token, web);
        SetVisible(tokenHint, web);
        SetVisible(baseLabel, custom);
        SetVisible(baseUrl, custom);
        SetVisible(keyLabel, !web);
        SetVisible(key, !web);
    }

    static void SetVisible(UIElement element, bool visible) =>
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    string WebToken()
    {
        var chatWeb = Kind(ChatProvider) == "deepseek-web";
        var codingWeb = Kind(CodingProvider) == "deepseek-web";
        if (chatWeb)
            return ChatToken.Text.Trim();
        if (codingWeb)
            return CodingToken.Text.Trim();
        return "";
    }

    static string Kind(ComboBox provider) =>
        (provider.SelectedItem as ComboBoxItem)?.Tag as string ?? "deepseek-web";

    void SyncToken(TextBox source, TextBox other)
    {
        if (other.Text == source.Text)
            return;
        _suppress = true;
        other.Text = source.Text;
        _suppress = false;
    }

    async void TestChat_Click(object sender, RoutedEventArgs e) =>
        ChatTest.Text = await PrepareAndProbe(Models.Chat, ChatTest);

    async void TestCoding_Click(object sender, RoutedEventArgs e) =>
        CodingTest.Text = await PrepareAndProbe(Models.Coding, CodingTest);

    async Task<string> PrepareAndProbe(ModelRoute route, TextBlock result)
    {
        var models = Models;
        if (route.Provider == "deepseek-web")
        {
            if (string.IsNullOrWhiteSpace(models.DeepSeekWebToken))
                return "Paste the chat.deepseek.com token in this connection, then test again.";

            if (_bridge != null)
            {
                result.Text = "Starting the local bridge…";
                await _bridge.EnsureAsync(models);
                if (!_bridge.Status.StartsWith("Bridge running", StringComparison.Ordinal))
                    return _bridge.Status;
            }
        }

        return await ProbeAsync(route, models);
    }

    static async Task<string> ProbeAsync(ModelRoute route, ModelsConfig parent)
    {
        var baseUrl = route.ResolveBaseUrl(parent);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl.TrimEnd('/') + "/models");
            var key = route.ResolveApiKey(parent);
            if (!string.IsNullOrWhiteSpace(key))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                return $"{(int)response.StatusCode} from {baseUrl}";
            using var json = JsonDocument.Parse(body);
            var count = json.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? data.GetArrayLength()
                : 0;
            return count > 0 ? $"Reachable. {count} models at {baseUrl}" : $"Reachable at {baseUrl}";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    void Notify()
    {
        if (!_suppress)
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
