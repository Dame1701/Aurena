// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Models;

namespace AudioTransformation.Plugin.CdRipper;

internal interface IDiscService
{
    /// <summary>Read the CD TOC, optionally enrich with MusicBrainz metadata.</summary>
    Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Rip a single track to a WAV at <paramref name="outputWavPath" /> — the raw read, no encoding. The
    ///     workflow <c>cd-rip</c> node calls this to produce the temp WAVs that the shared <c>encode</c> node
    ///     then transcodes to the user's profile.
    /// </summary>
    Task RipTrackToWavAsync(
        DiscTrack track,
        string device,
        string outputWavPath,
        IProgress<double> progress,
        CancellationToken cancellationToken = default);

    /// <summary>Play a CD track for preview via the system audio output. Returns when playback ends or is cancelled.</summary>
    Task PlayTrackAsync(DiscTrack track, string device, CancellationToken cancellationToken = default);

    /// <summary>Stop any in-progress preview playback.</summary>
    Task StopPlaybackAsync();

    /// <summary>Eject the disc from the given device.</summary>
    Task EjectAsync(string device);

    /// <summary>Return all optical drives visible to the OS.</summary>
    Task<IReadOnlyList<CdDriveInfo>> GetAvailableDrivesAsync();
}