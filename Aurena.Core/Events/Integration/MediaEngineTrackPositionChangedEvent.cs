// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record MediaEngineTrackPositionChangedEvent(TrackId TrackId, float Position, TimeSpan Duration)
    : AppEvent, IIntegrationEvent;