// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Core.Abstractions;

// A track whose FilePath is relative to a media pool's root. URL-backed and
// placeholder tracks remain plain ITrack — only pool-backed tracks carry a pool id.
public interface IFileTrack : ITrack
{
    MediaPoolId MediaPoolId { get; }
}
