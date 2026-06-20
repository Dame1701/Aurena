// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.Models;

namespace Aurena.Core;

public interface IAudioPlayService
{
    public TrackCollection? PlayingTrackCollection { get; }

    public int PlayingTrackIndex { get; }

    public TrackPlayMode TrackPlayMode { get; set; }

    public PlayerState State { get; }

    /// <summary>
    ///     True while the engine is servicing a slow seek (e.g. a SID seek that re-runs emulation
    ///     up to the target). Lets the UI show a "calculating" affordance and hold the position bar.
    /// </summary>
    public bool IsSeeking { get; }

    public float Position { get; set; }

    public float Volume { get; set; }

    public bool IsMuted { get; set; }

    public Func<ITrack?>? NextTrackProvider { get; set; }

    /// <summary>
    ///     Called after the service has advanced to the track returned by
    ///     <see cref="NextTrackProvider" />. The provider should dequeue or update its
    ///     state here. Also called with an empty queue (provider returned null) so the
    ///     provider can perform any necessary cleanup before playback stops.
    /// </summary>
    public Action? TrackAdvancedByProvider { get; set; }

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

    /// <summary>
    ///     When set, called whenever the service needs to know what track comes next —
    ///     for both crossfade preloading and natural track-end advancement. The delegate
    ///     should peek without consuming; the service calls <see cref="TrackAdvancedByProvider" />
    ///     after it has committed to playing the returned track. When null, the service
    ///     uses its own play-mode logic (Normal / Shuffle / Repeat).
    /// </summary>
    /// <summary>
    ///     Re-evaluates and preloads the next track. Call this when the next-track
    ///     source changes while a track is already playing — e.g. a jukebox entry was
    ///     added to a previously empty queue.
    /// </summary>
    public void UpdateNextTrack();
}