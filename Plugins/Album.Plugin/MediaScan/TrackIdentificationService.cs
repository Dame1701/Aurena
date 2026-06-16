// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using File = TagLib.File;

namespace Album.Plugin.MediaScan;

internal interface ITrackIdentificationService
{
    void ClearCache();
    Task<string> GetFirstReleaseDateAsync(string releaseGroupId, string releaseId, CancellationToken ct = default);
    IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId);

    Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber,
        string? mbRecordingId, CancellationToken ct = default);

    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default);

    // The album's current concurrency token, for a pre-save conflict check; null if it's gone.
    Task<Guid?> GetAlbumVersionAsync(AlbumId albumId, CancellationToken ct = default);

    // The whole album edit — album fields, every track's details, and any moved file paths — committed as
    // one transaction under the album's optimistic-concurrency check, so a rejected or failed save can't
    // leave the album renamed but its tracks half-updated.
    Task<AlbumUpdateOutcome> SaveAlbumEditAsync(AlbumId albumId, string name, string artist, uint year,
        IReadOnlyList<string> absoluteTrackPaths, IReadOnlyList<TrackDetailUpdate> trackUpdates,
        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null, Guid expectedVersion = default,
        string? directoryPath = null, CancellationToken ct = default);

    Task IdentifyTracksAsync(IReadOnlyList<string> absolutePaths, MediaPoolItem? pool, bool forceRescan,
        Action<FileScanResult>? onResult, CancellationToken ct = default);
}

// One track's staged detail edit, applied to the album's loaded track graph within SaveAlbumEditAsync.
internal sealed record TrackDetailUpdate(
    TrackId TrackId,
    string Name,
    int Index,
    int DiscNumber,
    string? MbRecordingId);

// Result of a concurrency-checked album metadata update.
internal enum AlbumUpdateOutcome
{
    Updated,
    NotFound,

    // Another writer changed the album since the caller loaded it; the caller's write was rejected and
    // the library was reconciled to the current row.
    Conflict
}

internal enum FileScanStatus
{
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

internal record FileScanResult(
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

    public Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber,
        string? mbRecordingId, CancellationToken ct = default)
    {
        return WithRepositoryAsync(async (repo, unitOfWork) =>
        {
            await repo.UpdateTrackDetailsAsync(trackId, name, index, discNumber, mbRecordingId);
            await unitOfWork.SaveChangesAsync(ct);
        });
    }

    public Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default)
    {
        return WithRepositoryAsync(async (repo, unitOfWork) =>
        {
            await repo.UpdateTrackFilePathsAsync(newRelativePaths);
            await unitOfWork.SaveChangesAsync(ct);
        });
    }

    /// <summary>
    ///     Reads sidecars for all track paths, aggregates genres by frequency,
    ///     and persists them to the album's Genres column in the database.
    /// </summary>
    public async Task<Guid?> GetAlbumVersionAsync(AlbumId albumId, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        return await repo.GetAlbumVersionAsync(albumId);
    }

    public async Task<AlbumUpdateOutcome> SaveAlbumEditAsync(
        AlbumId albumId,
        string name,
        string artist,
        uint year,
        IReadOnlyList<string> absoluteTrackPaths,
        IReadOnlyList<TrackDetailUpdate> trackUpdates,
        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null,
        Guid expectedVersion = default,
        string? directoryPath = null,
        CancellationToken ct = default)
    {
        var aggregated = await sidecarService.AggregateGenresAsync(absoluteTrackPaths, ct);

        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        var album = await repo.GetAlbumByIdAsync(albumId);
        if (album is null)
        {
            return AlbumUpdateOutcome.NotFound;
        }

        album.Name = name;
        album.Artist = artist;
        album.Year = year;
        if (!string.IsNullOrEmpty(directoryPath))
        {
            album.DirectoryPath = directoryPath;
        }

        if (aggregated.Count > 0)
        {
            album.Genres = [..aggregated];
        }

        await repo.AddOrUpdateAsync(album);

        // Enforce the check against the version the editor loaded, so a change committed during the edit
        // session is rejected rather than silently overwritten. An Empty expected version opts out
        // (last-write-wins): a row created before the token existed, or a caller that doesn't track
        // versions — rather than always conflicting against a now-stamped row.
        if (expectedVersion != Guid.Empty)
        {
            repo.ExpectVersion(album, expectedVersion);
        }

        // Stage the track edits on the same context (the album's tracks are already loaded and tracked by
        // GetAlbumByIdAsync), so the album row, its tracks and their moved paths persist in one SaveChanges
        // — one transaction — rather than the album plus N per-track commits. The album concurrency check
        // then gates the entire edit: a conflict rolls every staged change back together.
        foreach (var update in trackUpdates)
        {
            await repo.UpdateTrackDetailsAsync(
                update.TrackId, update.Name, update.Index, update.DiscNumber, update.MbRecordingId);
        }

        if (newRelativePaths is { Count: > 0 })
        {
            await repo.UpdateTrackFilePathsAsync(newRelativePaths);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            messageBus.Publish(new AlbumUpdatedEvent(album));
            return AlbumUpdateOutcome.Updated;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The store wins: reconcile the cache/UI to the current row and report the conflict so the
            // editor can warn the user. Re-read in a fresh scope (the failed save's context is poisoned).
            await ReconcileAlbumAsync(albumId);
            logger.LogWarning("Concurrent change to album {Id}; update rejected and reloaded", albumId);
            return AlbumUpdateOutcome.Conflict;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to save album edit for {Id}", albumId);
            return AlbumUpdateOutcome.NotFound;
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

    private async Task ReconcileAlbumAsync(AlbumId albumId)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var current = await repo.GetAlbumByIdReadOnlyAsync(albumId);
        if (current is not null)
        {
            messageBus.Publish(new AlbumUpdatedEvent(current));
        }
    }

    private async Task<FileScanResult> IdentifyFileAsync(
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

        var scanStatus = recording.Confidence >= settings.MinimumConfidence
            ? FileScanStatus.Matched
            : FileScanStatus.LowConfidence;

        return new FileScanResult(absolutePath, tags.Title, tags.Artist, recording, scanStatus);
    }

    private async Task WithRepositoryAsync(Func<IAlbumRepository, IUnitOfWork<AlbumContext>, Task> work)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await work(repo, unitOfWork);
    }

    private TrackTags ReadCurrentTags(string filePath, double minimumConfidence)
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
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read tags from {FilePath}; identifying with empty tags", filePath);
            return TrackTags.Empty;
        }
    }

    private static bool HasSufficientTags(TrackTags tags)
    {
        return !string.IsNullOrEmpty(tags.MbRecordingId) ||
               (!string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist));
    }
}