// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.Events;

internal sealed record AlbumSortChangedEvent(AlbumSortMode SortMode, bool SortDescending) : AppEvent, IDomainEvent;