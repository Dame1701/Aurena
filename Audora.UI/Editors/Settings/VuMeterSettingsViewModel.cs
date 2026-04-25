// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.UI.Editors;

public class VuMeterSettingsViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly VuMeterSettings _settings;
    private bool _pinkNoiseCorrection;

    public VuMeterSettingsViewModel() : this(DesignStubs.MessageBus, new VuMeterSettings())
    {
    }

    public VuMeterSettingsViewModel(IMemoryMessageBus messageBus, VuMeterSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;
        _pinkNoiseCorrection = settings.PinkNoiseCorrection;
    }

    public bool PinkNoiseCorrection
    {
        get => _pinkNoiseCorrection;
        set
        {
            this.RaiseAndSetIfChanged(ref _pinkNoiseCorrection, value);
            _messageBus.Publish(new VuMeterSettingsChangedEvent(value, _settings.ShowEqVuMeter));
        }
    }
}