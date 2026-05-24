// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Core.Abstractions;

public interface ITrack
{
    TrackId Id { get; }
    string SourceId { get; }
    string Name { get; }
    int Index { get; }
    int DiscNumber { get; }
    TimeSpan Duration { get; }
    string FilePath { get; }
    int SubsongIndex { get; }
}