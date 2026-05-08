// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.Models;

namespace Audora.Core;

public interface IAudioPlayService
{
    public TrackCollection? PlayingTrackCollection { get; }

    public int PlayingTrackIndex { get; }

    public TrackPlayMode TrackPlayMode { get; set; }

    public PlayerState State { get; }

    public float Position { get; set; }

    public float Volume { get; set; }

    public bool IsMuted { get; set; }

    public ITrack? GetTrackFromIndex(int index);

    public void Play();

    public void Pause();

    public void Stop();

    public void SkipPreviousTrack();

    public void SkipNextTrack();

    /// <summary>
    ///     Immediately finalises any active crossfade so the next seek lands on the
    ///     correct (incoming) pipeline. No-op when no crossfade is in progress.
    /// </summary>
    public void CommitCrossfade();
}