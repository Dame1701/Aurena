// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;

namespace Audora.Playlists.Models;

public sealed class UnresolvedTrack : ITrack
{
    public UnresolvedTrack(string trackId)
    {
        Name = $"[Unresolved: {trackId}]";
    }

    public TrackId Id => default;
    public string SourceId => string.Empty;
    public string Name { get; }
    public int Index => 0;
    public int DiscNumber => 0;
    public TimeSpan Duration => TimeSpan.Zero;
    public string FilePath => string.Empty;
    public int SubsongIndex => 0;
}