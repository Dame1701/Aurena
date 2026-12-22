// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Core;

public interface IAudioPlayService
{
    public TrackCollection? PlayingTrackCollection { get; }

    public int PlayingTrackIndex { get; }

    /// <summary>
    ///     Whether skipping to a previous track is possible right now under the active play mode — false when
    ///     nothing is playing, or a forward-only source (Jukebox) / a shuffle with no heard history yet has
    ///     nothing behind the current track. The transport uses this to grey its previous button. A pure
    ///     read, safe to call off the playback lane.
    /// </summary>
    public bool CanSkipPrevious { get; }

    /// <summary>
    ///     The order axis: false plays the collection sequentially, true shuffles it. Orthogonal to
    ///     <see cref="Loop" />.
    /// </summary>
    public bool Shuffle { get; set; }

    /// <summary>
    ///     The loop axis: <see cref="LoopMode.Off" /> plays through and stops, <see cref="LoopMode.All" /> loops
    ///     the whole set, <see cref="LoopMode.One" /> repeats the current track. Orthogonal to <see cref="Shuffle" />.
    /// </summary>
    public LoopMode Loop { get; set; }

    public PlayerState State { get; }

    /// <summary>
    ///     True while the engine is servicing a slow seek (e.g. a SID seek that re-runs emulation
    ///     up to the target). Lets the UI show a "calculating" affordance and hold the position bar.
    /// </summary>
    public bool IsSeeking { get; }

    /// <summary>
    ///     Playback position as a percentage (0–100) of the playing track's full, real duration — the
    ///     single canonical space every client seeks in; get/set talks straight to the engine. A client
    ///     that presents a different scale (e.g. the desktop transport shortens its bar by the crossfade
    ///     window so it reaches 100% at the fade-out point) must convert to/from this real-duration space
    ///     at its own edge; the service deliberately knows nothing of any client's bar layout.
    /// </summary>
    public float Position { get; set; }

    public float Volume { get; set; }

    public bool IsMuted { get; set; }

    /// <summary>
    ///     Whose volume <see cref="Volume" /> is reading and writing right now — Aurena's own, the output
    ///     device's while bit-perfect output is on, or nobody's where that device has no control of its
    ///     own. A client shows the difference; it never has to work it out.
    /// </summary>
    public AudioVolumeSource VolumeSource { get; }

    /// <summary>
    ///     Installs an external next-track strategy that overrides the built-in play modes while set — the
    ///     extensibility seam the Jukebox uses to drive playback from its own queue. The navigator peeks
    ///     without consuming and is told when a move commits (see <see cref="ITrackNavigator" />); the
    ///     service funnels it back into its single ownership of playback state rather than letting the
    ///     plugin mutate a copy. See <c>docs/playback-collection-boundary.md</c>.
    /// </summary>
    public void SetNavigatorOverride(ITrackNavigator navigator);

    /// <summary>
    ///     Removes any navigator override installed by <see cref="SetNavigatorOverride" />, returning next-
    ///     track selection to the active play mode (Normal / Shuffle / Repeat).
    /// </summary>
    public void ClearNavigatorOverride();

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
    ///     Re-evaluates and preloads the next track. Call this when the next-track
    ///     source changes while a track is already playing — e.g. a jukebox entry was
    ///     added to a previously empty queue.
    /// </summary>
    public void UpdateNextTrack();
}