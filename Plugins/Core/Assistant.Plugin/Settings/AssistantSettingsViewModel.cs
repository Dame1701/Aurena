// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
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
    private readonly IMemoryMessageBus _messageBus;
    private readonly OllamaModelCatalog _modelCatalog;
    private readonly AssistantSettings _settings;
    private string _connectionStatus = string.Empty;
    private bool _connectionStatusIsError;
    private bool _enabled;
    private string _endpoint;
    private int _historyTurns;
    private string _model;
    private int _trackLimit;

    public AssistantSettingsViewModel(IMemoryMessageBus messageBus, AssistantSettings settings, OllamaModelCatalog modelCatalog)
    {
        _messageBus = messageBus;
        _settings = settings;
        _modelCatalog = modelCatalog;
        _enabled = settings.Enabled;
        _endpoint = settings.Endpoint;
        _model = settings.Model;
        _trackLimit = settings.TrackLimit;
        _historyTurns = settings.HistoryTurns;

        ApplyCommand = ReactiveCommand.CreateFromTask(ApplyAsync);
        CheckConnectionCommand = ReactiveCommand.CreateFromTask(CheckConnectionAsync);
    }

    public bool AssistantEnabled
    {
        get => _enabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _enabled, value);
            // Persist on toggle-off (the Apply button greys out with the section); probe the server when
            // switched on so the status line and model suggestions fill in without a manual Apply.
            OnFeatureToggled(value, ApplyCommand,
                onEnabled: () => CheckConnectionCommand.Execute().Subscribe());
        }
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

    // Populated by CheckConnectionAsync from the Ollama server's installed models, so the editor's model box
    // can suggest what is actually pulled instead of relying on the user to recall an exact tag.
    public ObservableCollection<string> AvailableModels { get; } = [];

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }
    public ReactiveCommand<Unit, Unit> CheckConnectionCommand { get; }

    // Probe the server as soon as the editor opens so the status reflects reality without a click — but only
    // while enabled, so a disabled assistant contacts nothing.
    public void Initialise()
    {
        if (_enabled)
        {
            CheckConnectionCommand.Execute().Subscribe();
        }
    }

    private async Task ApplyAsync()
    {
        _settings.Enabled = _enabled;
        _settings.Endpoint = _endpoint;
        _settings.Model = _model;
        _settings.TrackLimit = _trackLimit;
        _settings.HistoryTurns = _historyTurns;
        _messageBus.Publish(new AssistantSettingsChangedEvent(_enabled, _endpoint, _model, _trackLimit, _historyTurns));

        if (!_enabled)
        {
            // Disabled: nothing to reach, so clear any stale status/suggestions instead of probing Ollama.
            OnUi(() =>
            {
                ConnectionStatus = string.Empty;
                ConnectionStatusIsError = false;
                AvailableModels.Clear();
            });
            return;
        }

        await CheckConnectionAsync();
    }

    // Reachability probe against the edited endpoint (not the saved one) so the user sees whether what they
    // typed works. Listing the installed models both confirms the Ollama HTTP API answers and fills the model
    // box's suggestions in one round trip.
    private async Task CheckConnectionAsync()
    {
        OnUi(() =>
        {
            ConnectionStatus = "Checking Ollama server…";
            ConnectionStatusIsError = false;
        });

        try
        {
            var models = await _modelCatalog.ListModelsAsync(_endpoint);
            OnUi(() =>
            {
                AvailableModels.Clear();
                foreach (var model in models)
                {
                    AvailableModels.Add(model.Name);
                }

                ConnectionStatus = $"Connected — {models.Count} model(s) available";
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
}