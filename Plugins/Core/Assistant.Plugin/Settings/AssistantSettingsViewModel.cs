// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Assistant.Plugin.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using ReactiveUI;

namespace Assistant.Plugin;

// Contributes the "Assistant (MCP)" section to the shared Settings editor. On Apply it writes the edited
// values straight into the shared AssistantSettings singleton (so the discovery tools pick them up live) and
// publishes AssistantSettingsChangedEvent, which the host persists and the agent service applies to its
// running conversation. Also probes the Ollama endpoint on open and on Apply so the user sees whether the
// server they've pointed at is actually reachable — mirroring Remote Web's status line.
internal sealed class AssistantSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly IMemoryMessageBus _messageBus;
    private readonly AssistantSettings _settings;
    private string _connectionStatus = string.Empty;
    private bool _connectionStatusIsError;
    private string _endpoint;
    private int _historyTurns;
    private string _model;
    private int _trackLimit;

    public AssistantSettingsViewModel(IMemoryMessageBus messageBus, AssistantSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;
        _endpoint = settings.Endpoint;
        _model = settings.Model;
        _trackLimit = settings.TrackLimit;
        _historyTurns = settings.HistoryTurns;

        ApplyCommand = ReactiveCommand.CreateFromTask(ApplyAsync);
        CheckConnectionCommand = ReactiveCommand.CreateFromTask(CheckConnectionAsync);
    }

    public string Endpoint
    {
        get => _endpoint;
        set => this.RaiseAndSetIfChanged(ref _endpoint, value);
    }

    public string Model
    {
        get => _model;
        set => this.RaiseAndSetIfChanged(ref _model, value);
    }

    public int TrackLimit
    {
        get => _trackLimit;
        set => this.RaiseAndSetIfChanged(ref _trackLimit, value);
    }

    public int HistoryTurns
    {
        get => _historyTurns;
        set => this.RaiseAndSetIfChanged(ref _historyTurns, value);
    }

    public string ConnectionStatus
    {
        get => _connectionStatus;
        private set => this.RaiseAndSetIfChanged(ref _connectionStatus, value);
    }

    public bool ConnectionStatusIsError
    {
        get => _connectionStatusIsError;
        private set => this.RaiseAndSetIfChanged(ref _connectionStatusIsError, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }
    public ReactiveCommand<Unit, Unit> CheckConnectionCommand { get; }

    // Probe the server as soon as the editor opens so the status reflects reality without a click.
    public void Initialise()
    {
        CheckConnectionCommand.Execute().Subscribe();
    }

    private async Task ApplyAsync()
    {
        _settings.Endpoint = _endpoint;
        _settings.Model = _model;
        _settings.TrackLimit = _trackLimit;
        _settings.HistoryTurns = _historyTurns;
        _messageBus.Publish(new AssistantSettingsChangedEvent(_endpoint, _model, _trackLimit, _historyTurns));
        await CheckConnectionAsync();
    }

    // Reachability ping against the edited endpoint (not the saved one) so the user sees whether what they
    // typed works. GET /api/tags confirms the Ollama HTTP API answers, not merely that a socket is open.
    private async Task CheckConnectionAsync()
    {
        OnUi(() =>
        {
            ConnectionStatus = "Checking Ollama server…";
            ConnectionStatusIsError = false;
        });

        try
        {
            using var response = await _http.GetAsync($"{_endpoint.TrimEnd('/')}/api/tags");
            response.EnsureSuccessStatusCode();
            OnUi(() =>
            {
                ConnectionStatus = "Connected to Ollama server";
                ConnectionStatusIsError = false;
            });
        }
        catch (Exception ex)
        {
            OnUi(() =>
            {
                ConnectionStatus = $"Cannot reach server: {ex.Message}";
                ConnectionStatusIsError = true;
            });
        }
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }
}