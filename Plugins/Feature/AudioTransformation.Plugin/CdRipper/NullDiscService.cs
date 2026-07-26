// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Data.Models;
using Aurena.UI;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>
///     <see cref="IDiscService" /> for platforms with no disc implementation yet (macOS; Windows until
///     <c>WindowsDiscService</c> lands). Registered so the seam is always non-null and callers never branch on
///     platform: the drive list comes back empty, so the UI simply offers no drive to rip from.
///     The rip methods throw — reaching them means a caller acted on a drive that was never offered.
/// </summary>
internal sealed class NullDiscService : IDiscService
{
    public Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default) =>
        Task.FromResult<Disc?>(null);

    public Task RipTrackToWavAsync(
        DiscTrack track,
        string device,
        string outputWavPath,
        IProgress<double> progress,
        CancellationToken cancellationToken = default) =>
        throw new PlatformNotSupportedException(NotSupported);

    public Task PlayTrackAsync(DiscTrack track, string device, CancellationToken cancellationToken = default) =>
        throw new PlatformNotSupportedException(NotSupported);

    public Task StopPlaybackAsync() => Task.CompletedTask;

    public Task EjectAsync(string device) => Task.CompletedTask;

    public Task<IReadOnlyList<CdDriveInfo>> GetAvailableDrivesAsync() =>
        Task.FromResult<IReadOnlyList<CdDriveInfo>>([]);

    private static string NotSupported =>
        $"CD ripping is not supported on {Environment.OSVersion.Platform}. No optical drive is available.";
}
