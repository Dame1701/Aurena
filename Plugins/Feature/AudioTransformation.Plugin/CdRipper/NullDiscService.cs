// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Models;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>
///     A no-op <see cref="IDiscService" /> — the drive list comes back empty and the rip methods throw. The
///     CD-rip feature is now gated to Linux (see <c>AddCdRipperServices</c>), so this is no longer a production
///     platform fallback; it survives only as the "no drives, no disc" stub for the design-time previewer.
/// </summary>
internal sealed class NullDiscService : IDiscService
{

    private static string NotSupported =>
        $"CD ripping is not supported on {Environment.OSVersion.Platform}. No optical drive is available.";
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
}