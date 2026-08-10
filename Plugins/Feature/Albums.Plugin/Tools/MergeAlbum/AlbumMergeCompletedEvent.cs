// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Tools.MergeAlbum;

internal sealed record AlbumMergeCompletedEvent(string OutputDirectory, MediaPoolId PoolId) : AppEvent, IDomainEvent;