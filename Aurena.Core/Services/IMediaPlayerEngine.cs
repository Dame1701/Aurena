// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Services;

public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    float Volume { get; set; }
    bool IsMuted { get; set; }
    bool IsSeeking => false;

    // The real duration of the currently loaded media, as known to the decoder — the single
    // source of truth for the playing timeline (position %, seek, time labels, crossfade
    // timing). May be zero until the stream has prerolled and the duration is queryable.
    TimeSpan Duration => TimeSpan.Zero;
    void Load(ITrack track);
    void Play();
    void Pause();
    void Stop();
    void PreloadNextTrack(ITrack? track);
    void CommitCrossfade();

    event EventHandler<TrackId>? PlaybackFinished;
    event EventHandler<PlayerState>? StateChanged;
    event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;
}