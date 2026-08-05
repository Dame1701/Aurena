// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record VuMeterSettingsChangedEvent(bool PinkNoiseCorrection, bool ShowEqVuMeter) : AppEvent, IIntegrationEvent;