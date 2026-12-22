// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Events;

// One streamed batch of track-less grid summaries. IsInitialBatch resets the grid (first batch of a
// load); later batches append. Domain event — carries a plugin-private summary type, consumed only
// within this assembly.
internal sealed record RetroCollectionsAddedEvent(
    ImmutableArray<RetroCollectionSummary> Collections,
    bool IsInitialBatch) : AppEvent, IDomainEvent;