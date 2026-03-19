// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Ripper.Plugin.Models;

namespace Ripper.Plugin.Services;

public interface IDiscService
{
    /// <summary>Read the CD TOC, optionally enrich with MusicBrainz metadata.</summary>
    Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default);

    /// <summary>Rip a single track to <paramref name="outputPath"/> (WAV).</summary>
    Task RipTrackAsync(
        DiscTrack          track,
        string             device,
        string             outputPath,
        IProgress<double>  progress,
        CancellationToken  cancellationToken = default);
}
