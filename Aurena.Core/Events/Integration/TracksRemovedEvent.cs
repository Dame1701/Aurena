// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record TracksRemovedEvent(ImmutableArray<TrackId> TrackIds) : AppEvent, IIntegrationEvent;