// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

// The selected audio output changed (or was established at startup). SinkName is the PipeWire/PulseAudio
// sink id the PCM bridge must route to explicitly — pipewire refuses to default-route to an unavailable
// (no-ELD) HDMI sink, so the bridge has to be born targeting the chosen device.
[MessagePackObject(true)]
public sealed record AudioOutputDeviceChangedEvent(string SinkName) : AppEvent;
