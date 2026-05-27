// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;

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
    void PreloadNextTrack(ITrack? track);
    void CommitCrossfade();
    bool IsSeeking => false;

    event EventHandler<TrackId>? PlaybackFinished;
    event EventHandler<PlayerState>? StateChanged;
    event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;
}