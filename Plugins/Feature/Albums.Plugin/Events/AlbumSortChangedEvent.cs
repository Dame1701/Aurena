// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.Events;

internal sealed record AlbumSortChangedEvent(AlbumSortMode SortMode, bool SortDescending) : AppEvent, IDomainEvent;