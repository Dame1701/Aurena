// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.Abstractions;

public interface ITrack
{
    TrackId Id { get; }
    SourceId SourceId { get; }
    string Name { get; }
    int Index { get; }
    int DiscNumber { get; }
    TimeSpan Duration { get; }
    string FilePath { get; }
    int SubsongIndex { get; }
}