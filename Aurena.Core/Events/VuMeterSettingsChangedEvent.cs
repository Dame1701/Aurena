// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record VuMeterSettingsChangedEvent(bool PinkNoiseCorrection, bool ShowEqVuMeter) : AppEvent;