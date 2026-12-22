// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Assistant.Plugin.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using ReactiveUI;
using Serilog;

namespace Assistant.Plugin;

// Contributes the "Assistant (MCP)" section to the shared Settings editor. Built on the shared
// NetworkedSettingsSectionViewModel so it behaves exactly like the other networked sections: edits are held
// until Save, and Save both persists and verifies. Persisting writes the values into the shared
// AssistantSettings singleton (so the discovery tools pick them up live) and publishes
// AssistantSettingsChangedEvent (which the host persists and the agent service applies to its running
// conversation); verifying probes the Ollama endpoint and reports the result as connection checks. Checks
// also run on open/enable so the section shows live status without a Save.
internal sealed class AssistantSettingsViewModel : NetworkedSettingsSectionViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly OllamaModelCatalog _modelCatalog;
    private readonly AssistantSettings _settings;
    private string _endpoint;
    private int _historyTurns;
    private string _model;
    private int _trackLimit;

    public AssistantSettingsViewModel(IMemoryMessageBus messageBus, AssistantSettings settings, OllamaModelCatalog modelCatalog)
        : base(settings.Enabled)
    {
        _messageBus = messageBus;
        _settings = settings;
        _modelCatalog = modelCatalog;
        _endpoint = settings.Endpoint;
        _model = settings.Model;
        _trackLimit = settings.TrackLimit;
        _historyTurns = settings.HistoryTurns;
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

    // Populated by the check run from the Ollama server's installed models, so the editor's model box can
    // suggest what is actually pulled instead of relying on the user to recall an exact tag.
    public ObservableCollection<string> AvailableModels { get; } = [];

    public override SettingsSectionCategory Category => SettingsSectionCategory.Assistant;

    protected override void Persist()
    {
        _settings.Enabled = IsEnabled;
        _settings.Endpoint = _endpoint;
        _settings.Model = _model;
        _settings.TrackLimit = _trackLimit;
        _settings.HistoryTurns = _historyTurns;
        _messageBus.Publish(new AssistantSettingsChangedEvent(IsEnabled, _endpoint, _model, _trackLimit, _historyTurns));
    }

    // Probe the Ollama endpoint using the current values. Listing the installed models both confirms the
    // Ollama HTTP API answers and fills the model box's suggestions in one round trip.
    protected override async Task PerformChecksAsync()
    {
        try
        {
            var models = await _modelCatalog.ListModelsAsync(_endpoint);
            await RunOnUi(() =>
            {
                AvailableModels.Clear();
                foreach (var model in models)
                {
                    AvailableModels.Add(model.Name);
                }
            });

            AddCheck("Ollama reachable", true, $"{_endpoint} — {models.Count} model(s)");

            var model = _model?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(model))
            {
                var loaded = models.Any(m => m.Name == model);
                AddCheck($"Model '{model}' loaded", loaded,
                    loaded ? "Found in Ollama" : $"Not found — run: ollama pull {model}");
            }
        }
        catch (Exception ex)
        {
            AddCheck("Ollama reachable", false, $"Nothing answered at {_endpoint}.");
            Log.Logger.Error(ex, "Ollama check against {Endpoint} failed", _endpoint);
        }
    }
}