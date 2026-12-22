// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.UI;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.MediaScan;

internal interface ITrackIdentifier
{
    // Identifies every file, up to a few at a time, reporting each result as it lands. One call is one
    // identification session: lookups MusicBrainz answered earlier are not trusted across sessions.
    Task IdentifyTracksAsync(IReadOnlyList<string> absolutePaths, MediaPoolItem? pool, bool forceRescan,
        Action<FileScanResult>? onResult, CancellationToken ct = default);
}

// Works out which MusicBrainz recording a file is: its existing sidecar if it has a confident one, else a
// title/artist search, else a fingerprint. Decides and reports; it saves nothing.
internal sealed class TrackIdentifier(
    IMetadataManagementService metadataManagementService,
    ISidecarService sidecarService,
    ITagReader tagReader,
    AcoustIdSettings settings,
    ILogger<TrackIdentifier> logger) : ITrackIdentifier
{
    private const double TagFallbackThreshold = 0.5;
    private const int NumberOfFpcalcInstancesToRunInParallel = 4;

    // A title/artist search hit is a guess: it has no recording id and says nothing about confidence of its
    // own. Capped here so neither the scan status nor the sidecar it ends up in can mistake it for an
    // identification.
    private const double TagSearchConfidence = 0.5;

    public async Task IdentifyTracksAsync(
        IReadOnlyList<string> absolutePaths,
        MediaPoolItem? pool,
        bool forceRescan,
        Action<FileScanResult>? onResult,
        CancellationToken ct = default)
    {
        metadataManagementService.ClearSessionCache();

        await Parallel.ForEachAsync(
            absolutePaths,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = NumberOfFpcalcInstancesToRunInParallel,
                CancellationToken = ct
            },
            async (path, token) =>
            {
                var result = await IdentifyFileAsync(path, forceRescan, token);
                onResult?.Invoke(result);
            });
    }

    private async Task<FileScanResult> IdentifyFileAsync(string absolutePath, bool forceRescan, CancellationToken ct)
    {
        var tags = await ReadCurrentTagsAsync(absolutePath, ct);

        // On a force-rescan always go straight to fingerprinting — the result becomes
        // a proposed sidecar for user review. Otherwise try to load the existing sidecar.
        MusicBrainzRecording? recording = null;
        IdentificationSource? source = null;
        if (!forceRescan)
        {
            recording = await ReadSidecarRecordingAsync(absolutePath);
            ct.ThrowIfCancellationRequested();

            // Discard a low-confidence sidecar so we fall through to a fresh lookup.
            if (recording is not null && recording.Confidence >= TagFallbackThreshold)
            {
                source = IdentificationSource.Sidecar;
            }
            else
            {
                recording = null;
            }
        }

        // Tag-based search: only on the non-force-rescan path when no sidecar exists.
        if (recording is null && !forceRescan && HasSufficientTags(tags))
        {
            recording = await SearchByTagsAsync(tags, ct);
            if (recording is not null)
            {
                source = IdentificationSource.TagSearch;
            }
        }

        // Fingerprint pipeline.
        if (recording is null)
        {
            if (string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, FileScanStatus.Failed,
                    "No AcoustID API key configured — add one in the Media Management settings");
            }

            var result = await metadataManagementService.IdentifyByFingerprintAsync(
                absolutePath, tags, settings.ApiKey, settings.MinimumConfidence, ct);

            if (result.Recording is null)
            {
                var (status, reason) = result.Status switch
                {
                    IdentificationStatus.FpcalcUnavailable =>
                        (FileScanStatus.Failed,
                            "fpcalc is not installed — install Chromaprint (macOS: brew install chromaprint; " +
                            "Debian/Ubuntu: sudo apt install libchromaprint-tools)"),
                    IdentificationStatus.FingerprintFailed =>
                        (FileScanStatus.Failed,
                            "Fingerprinting failed — the file may be corrupt or in an unsupported format"),
                    _ =>
                        (FileScanStatus.NoMatch, "No match found in AcoustID or MusicBrainz")
                };

                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, status, reason);
            }

            recording = result.Recording;
            source = IdentificationSource.Fingerprint;
        }

        var scanStatus = source != IdentificationSource.TagSearch && recording.Confidence >= settings.MinimumConfidence
            ? FileScanStatus.Matched
            : FileScanStatus.LowConfidence;

        return new FileScanResult(absolutePath, tags.Title, tags.Artist, recording, scanStatus, Source: source);
    }

    // A sidecar that names a recording stands for that recording at the confidence it was saved with. It
    // carries only what a sidecar holds, so artist and album are blank.
    private async Task<MusicBrainzRecording?> ReadSidecarRecordingAsync(string trackFilePath)
    {
        var sidecar = await sidecarService.ReadAsync(trackFilePath);
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId))
        {
            return null;
        }

        return new MusicBrainzRecording(
            sidecar.MbRecordingId, sidecar.Title, string.Empty,
            string.Empty, 0, (int)sidecar.TrackNumber,
            sidecar.Confidence, [], sidecar.Genres);
    }

    private async Task<MusicBrainzRecording?> SearchByTagsAsync(EmbeddedTags tags, CancellationToken ct)
    {
        var releases = await metadataManagementService.SearchReleasesByTagsAsync(tags, ct);
        return releases.Count == 0
            ? null
            : new MusicBrainzRecording(
                string.Empty, tags.Title, tags.Artist, string.Empty, tags.Year, (int)tags.TrackNumber,
                TagSearchConfidence, releases, []);
    }

    // A file whose tags cannot be read is still worth fingerprinting: identify it as if it had none.
    private async Task<EmbeddedTags> ReadCurrentTagsAsync(string filePath, CancellationToken ct)
    {
        try
        {
            return await tagReader.ReadAsync(filePath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to read tags from {FilePath}; identifying with empty tags", filePath);
            return EmbeddedTags.Empty;
        }
    }

    private static bool HasSufficientTags(EmbeddedTags tags)
        => !string.IsNullOrEmpty(tags.MbRecordingId) ||
           !string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist);
}
