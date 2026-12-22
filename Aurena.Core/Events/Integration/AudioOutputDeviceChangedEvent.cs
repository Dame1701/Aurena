// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// The selected audio output changed (or was established at startup). SinkName is the PipeWire/PulseAudio
// sink id the PCM bridge must route to explicitly — pipewire refuses to default-route to an unavailable
// (no-ELD) HDMI sink, so the bridge has to be born targeting the chosen device.
public sealed record AudioOutputDeviceChangedEvent(string SinkName) : AppEvent, IIntegrationEvent;