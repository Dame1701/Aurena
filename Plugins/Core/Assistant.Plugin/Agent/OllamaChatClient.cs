// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Assistant.Plugin.Agent;

// Thin wrapper over Ollama's POST /api/chat. Deliberately dynamic (JsonNode) rather than typed DTOs:
// the message list carries assistant tool_calls and tool results whose shapes we hand straight back to
// the model unchanged, so passing JSON through verbatim is simpler and less lossy than modelling it.
//
// The endpoint and model are read fresh each turn (via the two providers) rather than captured, so a host
// that backs them with live settings can retarget the server or switch models without rebuilding the loop.
internal sealed class OllamaChatClient(HttpClient http, Func<string> endpoint, Func<string> model)
{
    // One non-streaming chat turn. Returns the parsed response object (its "message" holds either the
    // assistant's text or its tool_calls). The tools array is the model's whole menu for this turn.
    public async Task<JsonObject> ChatAsync(JsonArray messages, JsonArray toolDefs, CancellationToken ct = default)
    {
        var request = new JsonObject
        {
            ["model"] = model(),
            ["stream"] = false,
            ["messages"] = messages.DeepClone(),
            ["tools"] = toolDefs.DeepClone(),
            // Low temperature: an agent should be deterministic — precise tool calls and tight
            // instruction-following (incl. output language) over creative, varied replies.
            ["options"] = new JsonObject
            {
                ["temperature"] = 0.2
            }
        };

        using var content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync($"{endpoint().TrimEnd('/')}/api/chat", content, ct);

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(DescribeError(response.StatusCode, body, model()), null, response.StatusCode);
        }

        return JsonNode.Parse(body)!.AsObject();
    }

    // Ollama reports failures as {"error":"…"} in the body — e.g. a 404 whose real cause is that the model tag
    // isn't pulled. EnsureSuccessStatusCode would throw that detail away, so lift the message out (and name the
    // model on a 404, since "model not found" is by far the most common cause).
    private static string DescribeError(HttpStatusCode status, string body, string model)
    {
        var detail = TryReadError(body);
        var prefix = status == HttpStatusCode.NotFound && string.IsNullOrEmpty(detail)
            ? $"model '{model}' not found — pull it in Ollama first"
            : detail;

        return string.IsNullOrEmpty(prefix)
            ? $"Ollama request failed ({(int)status} {status})"
            : $"Ollama request failed ({(int)status} {status}): {prefix}";
    }

    private static string TryReadError(string body)
    {
        try
        {
            return JsonNode.Parse(body) is JsonObject obj && obj["error"] is { } error
                ? error.GetValue<string>()
                : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}