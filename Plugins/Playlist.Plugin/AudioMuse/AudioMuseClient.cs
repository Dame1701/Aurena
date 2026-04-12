// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Playlist.Plugin.AudioMuse;

public sealed record AudioMuseSong(
    [property: JsonPropertyName("item_id")] string ItemId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("artist")] string Artist);

public sealed class AudioMuseClient
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(2) };
    private readonly AudioMuseSettings _settings;
    private readonly ILogger<AudioMuseClient> _logger;

    public AudioMuseClient(AudioMuseSettings settings, IMemoryMessageBus messageBus, ILogger<AudioMuseClient> logger)
    {
        _settings = settings;
        _logger = logger;

        messageBus.Subscribe<AudioMuseSettingsChangedEvent>(OnSettingsChanged);
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_settings.Url);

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
            ct);

        response.EnsureSuccessStatusCode();

        var raw = await response.Content.ReadAsStringAsync(ct);
        _logger.LogDebug("AudioMuse raw response: {Response}", raw);

        var result = JsonSerializer.Deserialize<ChatPlaylistResponse>(raw);
        var songs = result?.Response?.QueryResults ?? [];

        _logger.LogInformation("AudioMuse returned {Count} songs", songs.Count);

        return songs;
    }

    private object BuildPayload(string prompt)
    {
        // Build the request as a dictionary so we only include fields that are set,
        // avoiding overriding AudioMuse's configured defaults with empty strings.
        var d = new Dictionary<string, object> { ["userInput"] = prompt };

        if (!string.IsNullOrWhiteSpace(_settings.AiModel))
        {
            d["ai_model"] = _settings.AiModel;
        }
        
        if (!string.IsNullOrWhiteSpace(_settings.AiProvider))
        {
            d["ai_provider"] = _settings.AiProvider;
        }
        
        if (!string.IsNullOrWhiteSpace(_settings.OllamaServerUrl))
        {
            d["ollama_server_url"] = $"{_settings.OllamaServerUrl}/api/generate";
        }

        return d;
    }

    private void OnSettingsChanged(AudioMuseSettingsChangedEvent e)
    {
        _settings.Url = e.Url;
        _settings.ApiToken = e.ApiToken;
        _settings.AiProvider = e.AiProvider;
        _settings.AiModel = e.AiModel;
        _settings.OllamaServerUrl = e.OllamaServerUrl;
    }

    private sealed class ChatPlaylistResponse
    {
        [JsonPropertyName("response")]
        public ChatPlaylistInner? Response { get; set; }
    }

    private sealed class ChatPlaylistInner
    {
        [JsonPropertyName("query_results")]
        public List<AudioMuseSong>? QueryResults { get; set; }
    }
}
