// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;

namespace Audora.Core.Services;

public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    float Volume { get; set; }
    bool IsMuted { get; set; }
    void Load(ITrack track);
    void Play();
    void Pause();
    void Stop();

    /// <summary>
    ///     Pre-loads the given track into a secondary pipeline so it is ready to
    ///     blend in when crossfade begins. Pass <c>null</c> to cancel any pending
    ///     pre-load. No-op on engines that do not support crossfade.
    /// </summary>
    void PreloadNextTrack(ITrack? track);

    /// <summary>
    ///     Immediately finalises any active crossfade: the next pipeline is promoted
    ///     to current and the old one is torn down.  No-op if no crossfade is active
    ///     or the engine does not support crossfade.
    /// </summary>
    void CommitCrossfade();
}