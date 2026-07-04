// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Nodes;
using Aurena.Core;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Assistant.Plugin;

// The in-process agent loop behind the host's mini-player prompt. It is the SAME shape as the
// Assistant.Agent console: an MCP client (to this plugin's own server on loopback :3900, so the loop is
// identical to any external client) plus an Ollama client, looping prompt -> model -> execute tool calls
// -> feed results back, bounded by a hard iteration cap. Registered as IAssistantAgent so the host's mini
// player can drive it without knowing about the LLM or MCP.
internal sealed class AssistantAgentService : IAssistantAgent, IAsyncDisposable
{
    private const string McpEndpoint = "http://localhost:3900/";
    private const string OllamaEndpoint = "http://localhost:11434/";
    private const string Model = "qwen2.5:14b";

    // The loop has no intrinsic stop condition — it ends only when the model stops calling tools — so the
    // orchestrator supplies the bound. See the console's AgentLoop for the fuller rationale.
    private const int MaxIterations = 6;

    private const string SystemPrompt =
        "You control the Aurena music player through the provided tools. " +
        "To play music you must FIRST call search_library to find it, THEN call play with a 'ref' token " +
        "taken from one of those results — never invent a ref. Prefer acting through tools over talking. " +
        "When you have done what was asked, reply with one short sentence. " +
        "Always respond in English, whatever language the request is in.";

    private readonly HttpClient _ollamaHttp = new()
    {
        BaseAddress = new Uri(OllamaEndpoint),
        Timeout = TimeSpan.FromMinutes(5)
    };

    private readonly OllamaChatClient _ollama;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private McpClient? _mcp;
    private JsonArray? _toolDefs;

    public AssistantAgentService()
    {
        _ollama = new OllamaChatClient(_ollamaHttp, Model);
    }

    public async Task<string> AskAsync(string prompt, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var mcp = await EnsureConnectedAsync(ct);

        var messages = new JsonArray
        {
            Message("system", SystemPrompt),
            Message("user", prompt)
        };

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var response = await _ollama.ChatAsync(messages, _toolDefs!, ct);
            var message = response["message"]!.AsObject();
            messages.Add(message.DeepClone());

            var toolCalls = message["tool_calls"]?.AsArray();
            if (toolCalls is null || toolCalls.Count == 0)
            {
                return message["content"]?.GetValue<string>()?.Trim() ?? "(no reply)";
            }

            foreach (var call in toolCalls)
            {
                var function = call!["function"]!.AsObject();
                var name = function["name"]!.GetValue<string>();
                var arguments = function["arguments"];

                progress?.Report($"… {name}");
                var result = await CallToolAsync(mcp, name, arguments, ct);
                messages.Add(ToolMessage(name, result));
            }
        }

        return "Sorry — I couldn't complete that within the step limit.";
    }

    // Lazily connect to the MCP server on first use (Aurena and Ollama must both be up by then) and cache
    // the client + the Ollama tool definitions built from the discovered tools.
    private async Task<McpClient> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_mcp is not null)
        {
            return _mcp;
        }

        await _connectGate.WaitAsync(ct);
        try
        {
            if (_mcp is null)
            {
                var client = await McpClient.CreateAsync(
                    new HttpClientTransport(new HttpClientTransportOptions
                    {
                        Name = "Aurena mini player",
                        Endpoint = new Uri(McpEndpoint)
                    }),
                    cancellationToken: ct);

                _toolDefs = BuildToolDefs(await client.ListToolsAsync(cancellationToken: ct));
                _mcp = client;
            }
        }
        finally
        {
            _connectGate.Release();
        }

        return _mcp;
    }

    private static async Task<string> CallToolAsync(McpClient mcp, string name, JsonNode? arguments, CancellationToken ct)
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

    public async ValueTask DisposeAsync()
    {
        if (_mcp is not null)
        {
            await _mcp.DisposeAsync();
        }

        _ollamaHttp.Dispose();
        _connectGate.Dispose();
    }
}
