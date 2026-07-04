// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text;
using System.Text.Json.Nodes;

namespace Assistant.Plugin;

// Thin wrapper over Ollama's POST /api/chat, mirrored from the Assistant.Agent console. Dynamic JsonNode
// rather than typed DTOs because the message list carries assistant tool_calls and tool results whose
// shapes we hand straight back to the model. (Shared loop logic with the console is a candidate for a
// small extracted library — deferred.)
internal sealed class OllamaChatClient(HttpClient http, string model)
{
    public async Task<JsonObject> ChatAsync(JsonArray messages, JsonArray toolDefs, CancellationToken ct = default)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["stream"] = false,
            ["messages"] = messages.DeepClone(),
            ["tools"] = toolDefs.DeepClone(),
            // Low temperature: an agent should be deterministic — precise tool calls and tight
            // instruction-following (incl. output language) over creative, varied replies.
            ["options"] = new JsonObject { ["temperature"] = 0.2 }
        };

        using var content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync("api/chat", content, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(ct);
        return JsonNode.Parse(body)!.AsObject();
    }
}
