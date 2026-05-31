// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;

namespace Album.Plugin.Tools.MergeAlbum;

internal sealed record AlbumMergeCompletedEvent(string OutputDirectory, MediaPoolId PoolId) : AppEvent;