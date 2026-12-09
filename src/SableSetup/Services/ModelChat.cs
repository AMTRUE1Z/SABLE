using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SableSetup.Models;

namespace SableSetup.Services;

static class ModelChat
{
    public static async Task<string> SendAsync(
        ModelsConfig models,
        ModelRoute route,
        IReadOnlyList<(string Role, string Content)> history,
        CancellationToken cancellationToken)
    {
        var messages = new List<object>
        {
            new { role = "system", content = "You are Sable, a concise desktop assistant. Answer in plain sentences." }
        };
        foreach (var turn in history)
            messages.Add(new { role = turn.Role, content = turn.Content });

        var payload = JsonSerializer.Serialize(new
        {
            model = route.Model,
            messages,
            stream = false
        });

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        using var request = new HttpRequestMessage(HttpMethod.Post, route.ResolveBaseUrl(models).TrimEnd('/') + "/chat/completions")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        var key = route.ResolveApiKey(models);
        if (!string.IsNullOrWhiteSpace(key))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(Trim(body, 280));

        using var doc = JsonDocument.Parse(body);
        var message = doc.RootElement.GetProperty("choices")[0].GetProperty("message");
        var text = message.TryGetProperty("content", out var content) ? content.GetString() : null;
        if (string.IsNullOrWhiteSpace(text) && message.TryGetProperty("reasoning_content", out var reasoning))
            text = reasoning.GetString();
        return string.IsNullOrWhiteSpace(text) ? "The model returned an empty reply." : text.Trim();
    }

    static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
