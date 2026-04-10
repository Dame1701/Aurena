// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record VuMeterSettingsChangedEvent(bool PinkNoiseCorrection, bool ShowEqVuMeter) : AppEvent;
