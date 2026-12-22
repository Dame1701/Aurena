// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Assistant.Plugin.Diagnostics;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Assistant.Plugin.Agent;

// The orchestrator: the deterministic loop wrapped around a probabilistic core. It sends the prompt to
// the model with the MCP tool menu, executes whatever tool calls the model emits *against Aurena's MCP
// server*, feeds the results back, and repeats until the model stops calling tools — bounded by a hard
// iteration cap. The model only decides; this loop is what actually runs anything, so it reports what
// truly executed (via ToolActivity) rather than trusting the model's narration.
//
// Keeping the loop, the system prompt and the cap together means an agent-behaviour tweak is a single
// edit. How progress is surfaced is left to the host (AssistantAgentService) via the onActivity callback.
internal sealed class AgentLoop
{
    // An agent loop has no intrinsic stopping guarantee — it ends only when the model chooses to stop
    // emitting tool calls, and a confused model may never choose to. So the orchestrator imposes the
    // bound the model can't. One iteration = one LLM round-trip + the tool calls it asked for; a real
    // search→play is 2–3, leaving headroom for a self-correction or two.
    private const int MaxIterations = 6;

    private const string SystemPrompt =
        "You control the Aurena music player through the provided tools. " +
        "To play a specific song or album, call play with its NAME directly (e.g. play \"Sweet Child O' " +
        "Mine\") — the player finds and plays the best match, so you do not need to search first or copy a " +
        "ref token. Use search_library only when the user wants to browse or see what is available; you " +
        "may then call play with a ref from those results. " +
        "There are three ways to start music, chosen by intent: play for a specific named song or album; " +
        "play_artist for a mix of an artist's songs in general; play_genre for a style or kind of music. " +
        "Route on the request — a specific title means play, a general artist or \"some X\"/\"X songs\" " +
        "means play_artist, and a style word (jazz, classical, rock, 80s pop) means play_genre. " +
        "Examples: \"play Wish You Were Here\" -> play(\"Wish You Were Here\"); " +
        "\"play some Pink Floyd\" or \"play Pink Floyd songs\" -> play_artist(\"Pink Floyd\"); " +
        "\"put on some jazz\" or \"play classical\" -> play_genre(\"jazz\" / \"classical\"). " +
        "When a title exists as both ordinary music and a retro chiptune, play chooses the ordinary " +
        "(non-retro) one by default. If the user asks for the retro or chiptune version, pass source " +
        "\"Retro\" (and a platform too if they name a machine); if they name a particular library or source " +
        "(\"from Subsonic\", \"the Subsonic one\"), pass it as source. " +
        "Act decisively: when asked to play something, play it immediately — do not list options or ask " +
        "the user to choose. Prefer acting through tools over talking. " +
        "When confirming what you played, state only the track and album names exactly as they appear in " +
        "the play tool's result — never restate the title the user asked for unless the tool result " +
        "confirms it. " +
        "When you have done what was asked, reply with one short sentence. " +
        "Always respond in English, whatever language the request is in.";

    // Default turns of context carried between prompts (the current one plus five prior). A modest window:
    // enough for follow-ups like "play some more" without paying prefill/KV-cache cost for a long tail the
    // model rarely needs. Adjustable per instance (and, later, from the MCP settings editor).
    public const int DefaultHistoryTurns = 6;
    private readonly Conversation _conversation;
    private readonly ToolInvocationErrorSink? _errorSink;
    private readonly McpClient _mcp;

    private readonly OllamaChatClient _ollama;

    // Serializes runs: the conversation is now shared state across calls, so two overlapping prompts (e.g.
    // a double-tap on the mini player's send) must not interleave appends into the same history.
    private readonly SemaphoreSlim _runGate = new(1, 1);
    private readonly JsonArray _toolDefs;
    private readonly IReadOnlyDictionary<string, string> _toolDescriptions;

    // errorSink is the in-process bridge to the MCP server's swallowed tool exceptions (null for an external
    // client or a test that doesn't wire one): when a call comes back flagged as an error with the SDK's
    // opaque placeholder, the loop swaps in the real detail the sink captured server-side.
    public AgentLoop(OllamaChatClient ollama, McpClient mcp, IList<McpClientTool> tools,
        ToolInvocationErrorSink? errorSink = null, int historyTurns = DefaultHistoryTurns)
    {
        _ollama = ollama;
        _mcp = mcp;
        _errorSink = errorSink;
        _toolDefs = BuildToolDefs(tools);
        // The tool's own declared summary, keyed by name, so each reported call can say what it does.
        _toolDescriptions = tools.ToDictionary(t => t.Name, t => t.Description ?? string.Empty);
        _conversation = new Conversation(SystemPrompt, historyTurns);
    }

    // How many turns of context (current + prior) are carried between prompts. 1 disables memory (a cold
    // start each time). Wired to a setting later so the user can trade recall against latency/memory.
    public int HistoryTurns
    {
        get => _conversation.MaxTurns;
        set => _conversation.MaxTurns = value;
    }

    // The tool calls executed for the most recent prompt — name, arguments and result — so a host can show
    // exactly what the model selected and handed to the MCP server (execution transparency, on demand).
    public IReadOnlyList<ToolActivity> LastRunCommands { get; private set; } = [];

    // The user/assistant history currently held in context, oldest first — for a "show conversation" view.
    public IReadOnlyList<ConversationMessage> History => _conversation.Snapshot();

    // Starts a fresh conversation, forgetting everything but the system prompt.
    public void ResetConversation() => _conversation.Clear();

    // Runs one request to completion against the persistent conversation. onActivity, if supplied, is
    // invoked twice per tool call (before and after execution) so the caller can show what ran; formatting
    // is the caller's concern.
    public async Task<string> RunAsync(string userPrompt, Action<ToolActivity>? onActivity = null, CancellationToken ct = default)
    {
        await _runGate.WaitAsync(ct);
        try
        {
            return await RunLockedAsync(userPrompt, onActivity, ct);
        }
        finally
        {
            _runGate.Release();
        }
    }

    private async Task<string> RunLockedAsync(string userPrompt, Action<ToolActivity>? onActivity, CancellationToken ct)
    {
        _conversation.AddUser(userPrompt);
        _conversation.TrimToCap();

        var messages = _conversation.Messages;
        var commands = new List<ToolActivity>();
        LastRunCommands = commands;

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var response = await _ollama.ChatAsync(messages, _toolDefs, ct);
            var message = response["message"]!.AsObject();
            // Clone before appending: message is still owned by response, and a node can have only one parent.
            _conversation.Add((JsonObject)message.DeepClone());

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
                var argsText = arguments?.ToJsonString() ?? "{}";

                var description = _toolDescriptions.GetValueOrDefault(name, string.Empty);
                onActivity?.Invoke(new ToolActivity(name, argsText, null, description));
                var result = await CallToolAsync(name, arguments, ct);
                var completed = new ToolActivity(name, argsText, result, description);
                commands.Add(completed);
                onActivity?.Invoke(completed);

                // Append the tool's output as a tool message. On an error the output is a model-readable
                // ERROR string (from the MCP tool or the catch below), which the model reads on the next
                // turn like a compiler message and corrects itself — the self-correction loop.
                _conversation.Add(ToolMessage(name, result));
            }
        }

        return "Sorry — I couldn't complete that within the step limit.";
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
            var result = await _mcp.CallToolAsync(name, argMap, cancellationToken: ct);
            var text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

            // A tool that threw comes back flagged as an error carrying the SDK's opaque placeholder ("An
            // error occurred."), the real cause swallowed server-side. In-process we captured that cause into
            // the shared sink as it was logged; swap it in so the model — and the mini player's outcome line —
            // see what actually went wrong instead of the placeholder.
            if (result.IsError == true && _errorSink?.TryTake(name) is { } detail)
            {
                return $"ERROR calling {name}: {detail}";
            }

            return text;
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

    private static JsonObject ToolMessage(string toolName, string content) =>
        new()
        {
            ["role"] = "tool",
            ["tool_name"] = toolName,
            ["content"] = content
        };
}