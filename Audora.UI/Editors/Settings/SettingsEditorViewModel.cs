// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private bool _pinkNoiseCorrection;

    // Designer constructor
    public SettingsEditorViewModel() : this(new NullMessageBus(), new VuMeterSettings())
    {
    }

    public SettingsEditorViewModel(IMemoryMessageBus messageBus, VuMeterSettings vuMeterSettings)
    {
        _messageBus = messageBus;
        _pinkNoiseCorrection = vuMeterSettings.PinkNoiseCorrection;
    }

    public override MaterialIconKind Icon => MaterialIconKind.Cog;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";

    public bool PinkNoiseCorrection
    {
        get => _pinkNoiseCorrection;
        set
        {
            this.RaiseAndSetIfChanged(ref _pinkNoiseCorrection, value);
            _messageBus.Publish(new VuMeterSettingsChangedEvent(value));
        }
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public void Subscribe<T>(Action<T> handler) { }
        public void SubscribeAsync<T>(Func<T, Task> handler) { }
        public void Publish<T>(T domainEvent) where T : class { }
    }
}
