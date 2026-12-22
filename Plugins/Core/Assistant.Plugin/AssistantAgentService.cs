// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Assistant.Plugin.Agent;
using Assistant.Plugin.Diagnostics;
using Assistant.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using ModelContextProtocol.Client;

namespace Assistant.Plugin;

// The in-process agent behind the host's mini-player prompt. The loop itself, the Ollama client and the
// system prompt live in the Agent/ folder; this class is just the host-specific shell: it connects an MCP
// client to this plugin's own server on loopback :3900 (so the loop is identical to any external client),
// owns the lifecycle, and adapts the loop's progress to the mini player. Registered as IAssistantAgent so
// the host can drive it without knowing about LLM or MCP.
internal sealed class AssistantAgentService : IAssistantAgent, IAsyncDisposable
{
    private const string McpEndpoint = "http://localhost:3900/";
    private readonly SemaphoreSlim _connectGate = new(1, 1);

    // Retained until the loop is built (lazily, on first prompt), then it owns the value — so a setting
    // changed before the first prompt still takes effect. Seeded from the persisted settings and kept in
    // step with them via AssistantSettingsChangedEvent.
    private readonly ToolInvocationErrorSink _errorSink;

    private readonly OllamaChatClient _ollama;

    private readonly HttpClient _ollamaHttp = new()
    {
        Timeout = TimeSpan.FromMinutes(5)
    };
    private readonly AssistantSettings _settings;
    private bool _enabled;
    private int _historyTurns;
    private AgentLoop? _loop;
    private McpClient? _mcp;

    public AssistantAgentService(AssistantSettings settings, IMemoryMessageBus messageBus, ToolInvocationErrorSink errorSink)
    {
        _errorSink = errorSink;
        _settings = settings;
        // Endpoint and model are read live off the shared settings singleton (mutated in place by the
        // settings editor), so retargeting the server or switching models applies to the next prompt with
        // no rebuild — same reason the discovery tools read TrackLimit off this instance.
        _ollama = new OllamaChatClient(_ollamaHttp, () => settings.Endpoint, () => settings.Model);
        _historyTurns = settings.HistoryTurns;
        _enabled = settings.Enabled;
        messageBus.Subscribe<AssistantSettingsChangedEvent>(OnSettingsChanged);
    }

    // The master switch's live value, read off the shared settings singleton. Drives whether the host shows
    // the mini player's AI lane; kept in step via AssistantSettingsChangedEvent.
    public bool IsEnabled => _settings.Enabled;

    public event EventHandler? EnabledChanged;

    // Before the first prompt (no loop yet) there is nothing to show — an empty list, not a null. The
    // shared loop's types are mapped to the Core-level DTOs the host UI binds to, keeping the plugin's
    // MCP/agent types out of Aurena.Core.
    public IReadOnlyList<AssistantCommand> LastCommands => _loop?.LastRunCommands
        .Select(c => new AssistantCommand(c.Tool, c.Arguments, c.Result, c.Description))
        .ToList() ?? [];

    public IReadOnlyList<AssistantMessage> History =>
        _loop?.History.Select(m => new AssistantMessage(m.Role, m.Text)).ToList() ?? [];

    public void ResetConversation() => _loop?.ResetConversation();

    public async Task<string> AskAsync(string prompt, IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        // Master switch off: don't connect to the MCP server or Ollama — the server isn't even running.
        if (!_settings.Enabled)
        {
            return "The assistant is turned off. Enable it in Settings → Assistant (MCP).";
        }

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

    public async ValueTask DisposeAsync()
    {
        if (_mcp is not null)
        {
            await _mcp.DisposeAsync();
        }

        _ollamaHttp.Dispose();
        _connectGate.Dispose();
    }

    // Applies a settings change: the conversation-memory size (live if a loop exists) and, when the master
    // switch flipped, a notification so the host can show/hide the mini player's AI lane. Synchronous (field
    // writes + a same-thread event raise), so it stays inside the bus's per-subscriber serial queue.
    private void OnSettingsChanged(AssistantSettingsChangedEvent e)
    {
        ApplyHistoryTurns(e.HistoryTurns);
        if (e.Enabled != _enabled)
        {
            _enabled = e.Enabled;
            EnabledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Applies a new conversation-memory size, live if a loop already exists.
    private void ApplyHistoryTurns(int turns)
    {
        _historyTurns = turns;
        if (_loop is not null)
        {
            _loop.HistoryTurns = turns;
        }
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
                _loop = new AgentLoop(
                    _ollama, client, await client.ListToolsAsync(cancellationToken: ct), _errorSink, _historyTurns);
            }
        }
        finally
        {
            _connectGate.Release();
        }

        return _loop;
    }
}