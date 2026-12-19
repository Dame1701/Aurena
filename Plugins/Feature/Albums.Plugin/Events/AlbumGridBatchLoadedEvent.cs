// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Events;

internal sealed record AlbumGridBatchLoadedEvent(
    ImmutableArray<Models.AlbumSnapshot> Albums,
    bool PreSorted = false,
    bool IsInitialBatch = false)
    : AppEvent, IDomainEvent;