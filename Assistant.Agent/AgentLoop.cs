// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Assistant.Agent;

// The orchestrator: the deterministic loop wrapped around a probabilistic core. It sends the prompt to
// the model with the MCP tool menu, executes whatever tool calls the model emits *against Aurena's MCP
// server*, feeds the results back, and repeats until the model stops calling tools — bounded by a hard
// iteration cap. The model only decides; this loop is what actually runs anything, so it reports what
// truly executed rather than trusting the model's narration.
internal sealed class AgentLoop(OllamaChatClient ollama, McpClient mcp, IList<McpClientTool> tools)
{
    // An agent loop has no intrinsic stopping guarantee — it ends only when the model chooses to stop
    // emitting tool calls, and a confused model may never choose to. So the orchestrator imposes the
    // bound the model can't. One iteration = one LLM round-trip + the tool calls it asked for; a real
    // search→play is 2–3, leaving headroom for a self-correction or two.
    private const int MaxIterations = 6;

    private const string SystemPrompt =
        "You control the Aurena music player through the provided tools. " +
        "To play music you must FIRST call search_library to find it, THEN call play with a 'ref' token " +
        "taken from one of those results — never invent a ref. Prefer acting through tools over talking. " +
        "When you have done what was asked, reply with one short sentence. " +
        "Always respond in English, whatever language the request is in.";

    private readonly JsonArray _toolDefs = BuildToolDefs(tools);

    public async Task<string> RunAsync(string userPrompt, CancellationToken ct = default)
    {
        var messages = new JsonArray
        {
            Message("system", SystemPrompt),
            Message("user", userPrompt)
        };

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var response = await ollama.ChatAsync(messages, _toolDefs, ct);
            var message = response["message"]!.AsObject();
            messages.Add(message.DeepClone());

            var toolCalls = message["tool_calls"]?.AsArray();
            if (toolCalls is null || toolCalls.Count == 0)
            {
                // No tool call = the model's final answer for this request.
                return message["content"]?.GetValue<string>()?.Trim() ?? "(no reply)";
            }

            foreach (var call in toolCalls)
            {
                var function = call!["function"]!.AsObject();
                var name = function["name"]!.GetValue<string>();
                var arguments = function["arguments"];

                Console.WriteLine($"   ⚙ {name}({arguments?.ToJsonString() ?? "{}"})");
                var result = await CallToolAsync(name, arguments, ct);
                Console.WriteLine($"   ↳ {Truncate(result)}");

                // Append the tool's output as a tool message. On an error the output is a model-readable
                // ERROR string (from the MCP tool or the catch below), which the model reads on the next
                // turn like a compiler message and corrects itself — the self-correction loop.
                messages.Add(ToolMessage(name, result));
            }
        }

        return "(Sorry — I couldn't complete that within the step limit.)";
    }

    private async Task<string> CallToolAsync(string name, JsonNode? arguments, CancellationToken ct)
    {
        var argMap = new Dictionary<string, object?>();
        if (arguments is JsonObject argObject)
        {
            foreach (var (key, value) in argObject)
            {
                argMap[key] = value?.DeepClone();
            }
        }

        try
        {
            var result = await mcp.CallToolAsync(name, argMap, cancellationToken: ct);
            return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        }
        catch (Exception ex)
        {
            // Surface the failure as a tool result the model can act on, not an exception that kills the
            // loop. A hallucinated tool name or bad argument becomes a recovery prompt, not a crash.
            return $"ERROR calling {name}: {ex.Message}";
        }
    }

    private static JsonArray BuildToolDefs(IEnumerable<McpClientTool> tools)
    {
        var definitions = new JsonArray();
        foreach (var tool in tools)
        {
            definitions.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    // McpClientTool is an AIFunction; JsonSchema is its parameter schema — hand it to
                    // Ollama verbatim so the model sees exactly what the MCP server declared.
                    ["parameters"] = JsonNode.Parse(tool.JsonSchema.GetRawText())
                }
            });
        }

        return definitions;
    }

    private static JsonObject Message(string role, string content) =>
        new() { ["role"] = role, ["content"] = content };

    private static JsonObject ToolMessage(string toolName, string content) =>
        new() { ["role"] = "tool", ["tool_name"] = toolName, ["content"] = content };

    private static string Truncate(string text) =>
        text.Length <= 200 ? text : text[..200] + "…";
}
