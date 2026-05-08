// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Abstractions;

public interface ITrackSource
{
    string SourceId { get; }
    Task<ITrack?> ResolveAsync(string trackId);
}