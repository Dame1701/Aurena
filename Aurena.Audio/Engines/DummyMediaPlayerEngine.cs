// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;

namespace Aurena.Audio.Engines;

public sealed class DummyMediaPlayerEngine : IMediaPlayerEngine
{
    public PlayerState State { get; private set; } = PlayerState.NoMedia;
    public float Volume { get; set; }
    public bool IsMuted { get; set; }
    public float Position { get; set; }

    // CS0067: the null engine loads nothing, so it never finishes a track and never has a position to
    // report - only StateChanged has anything to say. The events stay because IMediaPlayerEngine declares
    // them and a real engine raises them; a subscriber to this one is meant to hear nothing.
#pragma warning disable CS0067
    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;
#pragma warning restore CS0067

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