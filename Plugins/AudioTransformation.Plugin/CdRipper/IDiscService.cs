// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Data.Models;
using Aurena.UI;

namespace AudioTransformation.Plugin.CdRipper;

internal interface IDiscService
{
    /// <summary>Read the CD TOC, optionally enrich with MusicBrainz metadata.</summary>
    Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default);

    /// <summary>Rip a single track to <paramref name="outputPath" /> using the given encoding profile.</summary>
    Task RipTrackAsync(
        DiscTrack track,
        string device,
        string outputPath,
        EncodingProfileItem encodingProfile,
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