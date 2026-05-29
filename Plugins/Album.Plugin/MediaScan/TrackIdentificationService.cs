// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using File = TagLib.File;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.MediaScan;

public interface ITrackIdentificationService
{
    void ClearCache();
    Task<string> GetFirstReleaseDateAsync(string releaseGroupId, string releaseId, CancellationToken ct = default);
    IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId);

    Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber,
        CancellationToken ct = default);

    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default);

    Task UpdateAlbumDetailsAsync(AlbumId albumId, string name, string artist, uint year,
        IReadOnlyList<string> absoluteTrackPaths, CancellationToken ct = default);

    Task IdentifyTracksAsync(IReadOnlyList<string> absolutePaths, MediaPoolItem? pool, bool forceRescan,
        Action<FileScanResult>? onResult, CancellationToken ct = default);

    Task<FileIndexStatus> IndexFileAsync(string absolutePath, MediaPoolItem pool, CancellationToken ct = default);

    Task<FileScanResult> IdentifyFileAsync(string absolutePath, MediaPoolItem? pool, bool forceRescan,
        CancellationToken ct = default);
}

public enum FileScanStatus
{
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

public enum FileIndexStatus
{
    FromSidecar,
    FromTags,
    Failed
}

public record FileScanResult(
    string FilePath,
    string TagTitle,
    string TagArtist,
    MusicBrainzRecording? Recording,
    FileScanStatus Status,
    string? FailureReason = null);

internal sealed class TrackIdentificationService(
    IMetadataManagementService metadataManagementService,
    ISidecarService sidecarService,
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    AcoustIdSettings settings,
    ILogger<TrackIdentificationService> logger) : ITrackIdentificationService
{
    private const double TagFallbackThreshold = 0.5;
    private const int NumberOfFpcalcInstancesToRunInParallel = 4;

    public void ClearCache()
    {
        metadataManagementService.ClearSessionCache();
    }

    public Task<string> GetFirstReleaseDateAsync(
        string releaseGroupId, string releaseId, CancellationToken ct = default)
    {
        return metadataManagementService.GetFirstReleaseDateAsync(releaseGroupId, releaseId, ct);
    }

    public IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId)
    {
        return metadataManagementService.GetCachedReleaseGroupGenres(releaseGroupId);
    }

    public async Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        await repo.UpdateTrackDetailsAsync(trackId, name, index, discNumber);
    }

    public async Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        await repo.UpdateTrackFilePathsAsync(newRelativePaths);
    }

    /// <summary>
    ///     Reads sidecars for all track paths, aggregates genres by frequency,
    ///     and persists them to the album's Genres column in the database.
    /// </summary>
    public async Task UpdateAlbumDetailsAsync(
        AlbumId albumId,
        string name,
        string artist,
        uint year,
        IReadOnlyList<string> absoluteTrackPaths,
        CancellationToken ct = default)
    {
        var aggregated = await sidecarService.AggregateGenresAsync(absoluteTrackPaths, ct);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is null)
            {
                return;
            }

            album.Name = name;
            album.Artist = artist;
            album.Year = year;
            if (aggregated.Count > 0)
            {
                album.Genres = [..aggregated];
            }

            await repo.AddOrUpdateAsync(album);
            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to update details for album {Id}", albumId);
        }
    }

    public async Task IdentifyTracksAsync(
        IReadOnlyList<string> absolutePaths,
        MediaPoolItem? pool,
        bool forceRescan,
        Action<FileScanResult>? onResult,
        CancellationToken ct = default)
    {
        await Parallel.ForEachAsync(
            absolutePaths,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = NumberOfFpcalcInstancesToRunInParallel,
                CancellationToken = ct
            },
            async (path, token) =>
            {
                var result = await IdentifyFileAsync(path, pool, forceRescan, token);
                onResult?.Invoke(result);
            });
    }

    public async Task<FileIndexStatus> IndexFileAsync(
        string absolutePath,
        MediaPoolItem pool,
        CancellationToken ct = default)
    {
        var tags = ReadCurrentTags(absolutePath, settings.MinimumConfidence);
        ct.ThrowIfCancellationRequested();

        var sidecar = await sidecarService.ReadAsync(absolutePath);
        if (sidecar is null)
        {
            await sidecarService.WriteBaselineAsync(absolutePath, tags);
        }

        var name = sidecar?.Title is { Length: > 0 } st ? st
            : tags.Title is { Length: > 0 } tt ? tt
            : Path.GetFileNameWithoutExtension(absolutePath);

        var trackIndex = sidecar is { TrackNumber: > 0 }
            ? (int)sidecar.TrackNumber
            : tags.TrackNumber > 0
                ? (int)tags.TrackNumber
                : 0;

        var discNumber = tags.DiscNumber > 0 ? (int)tags.DiscNumber : 1;
        var mbRecordingId = sidecar?.MbRecordingId is { Length: > 0 } id ? id : tags.MbRecordingId;

        var duration = TimeSpan.Zero;
        try
        {
            duration = File.Create(absolutePath)?.Properties.Duration ?? TimeSpan.Zero;
        }
        catch
        {
            // best-effort
        }

        var relativePath = FileUtilities.ToRelativePath(pool.RootPath, absolutePath);
        var track = new Models.AlbumTrack(relativePath)
        {
            Name = name,
            Index = trackIndex,
            DiscNumber = discNumber,
            Duration = duration,
            MediaPoolId = pool.Id,
            MbRecordingId = mbRecordingId
        };

        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            await repo.UpsertUnassignedTrackAsync(track);
            return sidecar is not null ? FileIndexStatus.FromSidecar : FileIndexStatus.FromTags;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to index '{File}'", absolutePath);
            return FileIndexStatus.Failed;
        }
    }

    public async Task<FileScanResult> IdentifyFileAsync(
        string absolutePath,
        MediaPoolItem? pool,
        bool forceRescan,
        CancellationToken ct = default)
    {
        var tags = ReadCurrentTags(absolutePath, settings.MinimumConfidence);
        ct.ThrowIfCancellationRequested();

        // On a force-rescan always go straight to fingerprinting — the result becomes
        // a proposed sidecar for user review. Otherwise try to load the existing sidecar.
        MusicBrainzRecording? recording = null;
        if (!forceRescan)
        {
            recording = await sidecarService.ReadAsRecordingAsync(absolutePath);
            ct.ThrowIfCancellationRequested();

            // Discard a low-confidence sidecar so we fall through to a fresh lookup.
            if (recording is not null && recording.Confidence < TagFallbackThreshold)
            {
                recording = null;
            }
        }

        // Tag-based search: only on the non-force-rescan path when no sidecar exists.
        if (recording is null && !forceRescan && HasSufficientTags(tags))
        {
            recording = await metadataManagementService.IdentifyByTagsAsync(tags, ct);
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
                absolutePath, tags, settings.ApiKey, ct);

            if (result.Recording is null)
            {
                var (status, reason) = result.Status switch
                {
                    IdentificationStatus.FpcalcUnavailable =>
                        (FileScanStatus.Failed,
                            "fpcalc is not installed — run: sudo apt install libchromaprint-tools"),
                    IdentificationStatus.FingerprintFailed =>
                        (FileScanStatus.Failed,
                            "Fingerprinting failed — the file may be corrupt or in an unsupported format"),
                    _ =>
                        (FileScanStatus.NoMatch, "No match found in AcoustID or MusicBrainz")
                };

                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, status, reason);
            }

            recording = result.Recording;
        }

        if (pool is not null)
        {
            await UpsertUnassignedTrackAsync(absolutePath, pool, recording, tags);
        }

        if (!string.IsNullOrEmpty(recording.MbRecordingId))
        {
            messageBus.Publish(new TrackFingerprintedEvent(absolutePath, recording.MbRecordingId));
        }

        var scanStatus = recording.Confidence >= settings.MinimumConfidence
            ? FileScanStatus.Matched
            : FileScanStatus.LowConfidence;

        return new FileScanResult(absolutePath, tags.Title, tags.Artist, recording, scanStatus);
    }

    private async Task UpsertUnassignedTrackAsync(
        string absolutePath, MediaPoolItem pool, MusicBrainzRecording recording, TrackTags tags)
    {
        try
        {
            var relativePath = FileUtilities.ToRelativePath(pool.RootPath, absolutePath);

            var duration = TimeSpan.Zero;
            try
            {
                duration = File.Create(absolutePath)?.Properties.Duration ?? TimeSpan.Zero;
            }
            catch
            {
                // best-effort
            }

            var track = new Models.AlbumTrack(relativePath)
            {
                Name = recording.Title,
                Index = tags.TrackNumber > 0 ? (int)tags.TrackNumber : recording.TrackNumber,
                DiscNumber = (int)(tags.DiscNumber > 0 ? tags.DiscNumber : 1),
                Duration = duration,
                MediaPoolId = pool.Id,
                MbRecordingId = recording.MbRecordingId
            };

            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            await repo.UpsertUnassignedTrackAsync(track);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to upsert track for '{File}'", absolutePath);
        }
    }

    private static TrackTags ReadCurrentTags(string filePath, double minimumConfidence)
    {
        try
        {
            using var tf = File.Create(filePath);
            if (tf is null)
            {
                return TrackTags.Empty;
            }

            var artist = tf.Tag.FirstAlbumArtist is { Length: > 0 } aa
                ? aa
                : tf.Tag.FirstPerformer ?? string.Empty;

            var genres = tf.Tag.Genres is { Length: > 0 } g
                ? (IReadOnlyList<string>)g.Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
                : [];

            return new TrackTags(
                tf.Tag.Title ?? string.Empty,
                artist,
                tf.Tag.Album ?? string.Empty,
                tf.Tag.Year,
                tf.Tag.Track,
                tf.Tag.Disc,
                tf.Tag.MusicBrainzTrackId ?? string.Empty,
                genres,
                minimumConfidence);
        }
        catch
        {
            return TrackTags.Empty;
        }
    }

    private static bool HasSufficientTags(TrackTags tags)
    {
        return !string.IsNullOrEmpty(tags.MbRecordingId) ||
               (!string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist));
    }
}