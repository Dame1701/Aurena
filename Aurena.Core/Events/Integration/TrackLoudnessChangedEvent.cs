// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

// Notification (past-tense fact, no IAppCommand): a track's loudness was set. Integration — the Album
// plugin mirrors it into its sidecar and the playback bridge reads it, both across assemblies. The
// Loudness payload is a deeply immutable record of primitives, safe to carry across bus lanes.
public sealed record TrackLoudnessChangedEvent(SourceId SourceId, TrackId TrackId, Loudness Loudness)
    : AppEvent, IIntegrationEvent;