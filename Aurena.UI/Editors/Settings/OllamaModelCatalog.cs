// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;

namespace Aurena.UI.Editors;

// Lists the models installed on an Ollama server (GET /api/tags), shared by every settings section that lets
// the user pick an Ollama model. Public because Assistant.Plugin's settings section consumes it across the
// assembly boundary. The endpoint is a per-call parameter, not captured, because two sections can point at
// different Ollama installs. Parsing is JsonDocument-based (reflection-free) to stay AOT-friendly.
public sealed class OllamaModelCatalog : IDisposable
{
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    public void Dispose()
    {
        _http.Dispose();
    }

    public async Task<IReadOnlyList<OllamaModel>> ListModelsAsync(string endpoint, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"{endpoint.TrimEnd('/')}/api/tags", ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        if (!document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<OllamaModel>(models.GetArrayLength());
        foreach (var model in models.EnumerateArray())
        {
            if (model.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
            {
                result.Add(new OllamaModel(name.GetString()!, SupportsTools(model)));
            }
        }

        return result;
    }

    // Newer Ollama reports a "capabilities" array per model (e.g. ["completion","tools"]); absent on older
    // servers, in which case we can't assert tool support and report false.
    private static bool SupportsTools(JsonElement model)
    {
        if (!model.TryGetProperty("capabilities", out var capabilities) || capabilities.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var capability in capabilities.EnumerateArray())
        {
            if (capability.ValueKind == JsonValueKind.String &&
                string.Equals(capability.GetString(), "tools", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

public readonly record struct OllamaModel(string Name, bool SupportsTools);