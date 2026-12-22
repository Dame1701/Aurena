// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Playlists.Plugin.AudioMuse;

public sealed record AudioMuseSong(
    [property: JsonPropertyName("item_id")]
    string ItemId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("artist")] string Artist);

internal sealed record ChatPlaylistRequest
{
    [JsonPropertyName("userInput")] public required string UserInput { get; init; }
    [JsonPropertyName("ai_model")] public string? AiModel { get; init; }
    [JsonPropertyName("ai_provider")] public string? AiProvider { get; init; }

    [JsonPropertyName("ollama_server_url")]
    public string? OllamaServerUrl { get; init; }
}

internal sealed class ChatPlaylistResponse
{
    [JsonPropertyName("response")] public ChatPlaylistInner? Response { get; set; }
}

internal sealed class ChatPlaylistInner
{
    [JsonPropertyName("query_results")] public List<AudioMuseSong>? QueryResults { get; set; }
}

public sealed class AudioMuseClient
{
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromMinutes(2)
    };
    private readonly ILogger<AudioMuseClient> _logger;
    private readonly AudioMuseSettings _settings;

    public AudioMuseClient(AudioMuseSettings settings, IMemoryMessageBus messageBus, ILogger<AudioMuseClient> logger)
    {
        _settings = settings;
        _logger = logger;

        messageBus.Subscribe<AudioMuseSettingsChangedEvent>(OnSettingsChanged);
    }

    public bool IsConfigured => _settings.Enabled && !string.IsNullOrWhiteSpace(_settings.Url);

    public async Task<List<AudioMuseSong>> GeneratePlaylistAsync(string prompt, CancellationToken ct = default)
    {
        _http.DefaultRequestHeaders.Authorization = !string.IsNullOrWhiteSpace(_settings.ApiToken)
            ? new AuthenticationHeaderValue("Bearer", _settings.ApiToken)
            : null;

        var payload = BuildPayload(prompt);

        var request = $"{_settings.Url.TrimEnd('/')}/chat/api/chatPlaylist";

        var response = await _http.PostAsJsonAsync(
            request,
            payload,
            AudioMuseJsonContext.Default.ChatPlaylistRequest,
            ct);

        response.EnsureSuccessStatusCode();

        var raw = await response.Content.ReadAsStringAsync(ct);
        _logger.LogDebug("AudioMuse raw response: {Response}", raw);

        var result = JsonSerializer.Deserialize(raw, AudioMuseJsonContext.Default.ChatPlaylistResponse);
        var songs = result?.Response?.QueryResults ?? [];

        _logger.LogInformation("AudioMuse returned {Count} songs", songs.Count);

        return songs;
    }

    private ChatPlaylistRequest BuildPayload(string prompt)
        => new()
        {
            UserInput = prompt,
            AiModel = _settings.AiModel.NullIfBlank(),
            AiProvider = _settings.AiProvider.NullIfBlank(),
            OllamaServerUrl = string.IsNullOrWhiteSpace(_settings.OllamaServerUrl)
                ? null
                : $"{_settings.OllamaServerUrl}/api/generate"
        };

    private void OnSettingsChanged(AudioMuseSettingsChangedEvent e)
    {
        _settings.Enabled = e.Enabled;
        _settings.Url = e.Url;
        _settings.ApiToken = e.ApiToken;
        _settings.AiProvider = e.AiProvider;
        _settings.AiModel = e.AiModel;
        _settings.OllamaServerUrl = e.OllamaServerUrl;
    }
}