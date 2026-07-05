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
// running conversation.
internal sealed class AssistantSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly AssistantSettings _settings;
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

        ApplyCommand = ReactiveCommand.Create(Apply);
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

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    // State is fully established from the injected settings in the constructor; nothing to refresh on open.
    public void Initialise()
    {
    }

    private void Apply()
    {
        _settings.Endpoint = _endpoint;
        _settings.Model = _model;
        _settings.TrackLimit = _trackLimit;
        _settings.HistoryTurns = _historyTurns;
        _messageBus.Publish(new AssistantSettingsChangedEvent(_endpoint, _model, _trackLimit, _historyTurns));
    }
}