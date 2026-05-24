// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Services;
using Audora.Core.TypedIds;

namespace Audora.Infrastructure.Services;

public sealed class DummyMediaPlayerEngine : IMediaPlayerEngine
{
    public PlayerState State { get; private set; } = PlayerState.NoMedia;
    public float Volume { get; set; }
    public bool IsMuted { get; set; }
    public float Position { get; set; }

    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;

    public void Load(ITrack track)
    {
    }

    public void Play()
    {
        State = PlayerState.Playing;
        StateChanged?.Invoke(this, State);
    }

    public void Pause()
    {
        State = PlayerState.Paused;
        StateChanged?.Invoke(this, State);
    }

    public void Stop()
    {
        State = PlayerState.NoMedia;
        StateChanged?.Invoke(this, State);
    }

    public void PreloadNextTrack(ITrack? track)
    {
    }

    public void CommitCrossfade()
    {
    }
}