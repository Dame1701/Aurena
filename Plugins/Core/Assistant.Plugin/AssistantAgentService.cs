// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Assistant.Core;
using Assistant.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using ModelContextProtocol.Client;

namespace Assistant.Plugin;

// The in-process agent behind the host's mini-player prompt. The loop itself, the Ollama client and the
// system prompt live in the shared Assistant.Core (same code the standalone console runs); this class is
// just the host-specific shell: it connects an MCP client to this plugin's own server on loopback :3900
// (so the loop is identical to any external client), owns the lifecycle, and adapts the loop's progress to
// the mini player. Registered as IAssistantAgent so the host can drive it without knowing about LLM or MCP.
internal sealed class AssistantAgentService : IAssistantAgent, IAsyncDisposable
{
    private const string McpEndpoint = "http://localhost:3900/";
    private const string OllamaEndpoint = "http://localhost:11434/";
    private const string Model = "qwen2.5:14b";

    private readonly HttpClient _ollamaHttp = new()
    {
        BaseAddress = new Uri(OllamaEndpoint),
        Timeout = TimeSpan.FromMinutes(5)
    };

    private readonly OllamaChatClient _ollama;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private McpClient? _mcp;
    private AgentLoop? _loop;

    // Retained until the loop is built (lazily, on first prompt), then it owns the value — so a setting
    // changed before the first prompt still takes effect. Seeded from the persisted settings and kept in
    // step with them via AssistantSettingsChangedEvent.
    private int _historyTurns;

    public AssistantAgentService(AssistantSettings settings, IMemoryMessageBus messageBus)
    {
        _ollama = new OllamaChatClient(_ollamaHttp, Model);
        _historyTurns = settings.HistoryTurns;
        messageBus.Subscribe<AssistantSettingsChangedEvent>(e => ApplyHistoryTurns(e.HistoryTurns));
    }

    // Applies a new conversation-memory size, live if a loop already exists. Handler is synchronous (a
    // single field/property write), so it stays inside the bus's per-subscriber serial queue.
    private void ApplyHistoryTurns(int turns)
    {
        _historyTurns = turns;
        if (_loop is not null)
        {
            _loop.HistoryTurns = turns;
        }
    }

    // Before the first prompt (no loop yet) there is nothing to show — an empty list, not a null. The
    // shared loop's types are mapped to the Core-level DTOs the host UI binds to, keeping the plugin's
    // MCP/agent types out of Aurena.Core.
    public IReadOnlyList<AssistantCommand> LastCommands =>
        _loop?.LastRunCommands.Select(c => new AssistantCommand(c.Tool, c.Arguments, c.Result, c.Description)).ToList() ?? [];

    public IReadOnlyList<AssistantMessage> History =>
        _loop?.History.Select(m => new AssistantMessage(m.Role, m.Text)).ToList() ?? [];

    public void ResetConversation() => _loop?.ResetConversation();

    public async Task<string> AskAsync(string prompt, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var loop = await EnsureConnectedAsync(ct);

        // The shared loop reports raw ToolActivity; the mini player only wants the acting step, so map the
        // call-start event (Result null) to a short "… tool" line and ignore the completion event.
        Action<ToolActivity>? onActivity = progress is null
            ? null
            : activity =>
            {
                if (activity.Result is null)
                {
                    progress.Report($"… {activity.Tool}");
                }
            };

        return await loop.RunAsync(prompt, onActivity, ct);
    }

    // Lazily connect to the MCP server on first use (Aurena and Ollama must both be up by then) and cache
    // the agent loop built from the discovered tools.
    private async Task<AgentLoop> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_loop is not null)
        {
            return _loop;
        }

        await _connectGate.WaitAsync(ct);
        try
        {
            if (_loop is null)
            {
                var client = await McpClient.CreateAsync(
                    new HttpClientTransport(new HttpClientTransportOptions
                    {
                        Name = "Aurena mini player",
                        Endpoint = new Uri(McpEndpoint)
                    }),
                    cancellationToken: ct);

                _mcp = client;
                _loop = new AgentLoop(_ollama, client, await client.ListToolsAsync(cancellationToken: ct), _historyTurns);
            }
        }
        finally
        {
            _connectGate.Release();
        }

        return _loop;
    }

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
