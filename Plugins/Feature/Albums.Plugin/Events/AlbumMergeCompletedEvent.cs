// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

internal sealed record AlbumMergeCompletedEvent(string OutputDirectory, MediaPoolId PoolId) : AppEvent, IDomainEvent;