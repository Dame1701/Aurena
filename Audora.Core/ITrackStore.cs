// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core;

public interface ITrackStore
{
    TrackCollection? GetItem(Guid id);

    /// <summary>
    ///     Returns the resolved absolute file path for a track, or null if unknown.
    /// </summary>
    string? ResolveTrackFilePath(TrackId trackId);
}