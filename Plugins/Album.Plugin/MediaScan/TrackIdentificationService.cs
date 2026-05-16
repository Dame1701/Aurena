// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Integrations.MusicBrainz;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using File = TagLib.File;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.MediaScan;

internal enum FileScanStatus
{
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

internal enum FileIndexStatus
{
    FromSidecar,
    FromTags,
    Failed
}

internal record FileScanResult(
    string FilePath,
    string TagTitle,
    string TagArtist,
    MusicBrainzRecording? Recording,
    FileScanStatus Status,
    string? FailureReason = null);

public sealed class TrackIdentificationService(
    FingerprintService fingerprintService,
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    MediaScanSettings settings,
    ILogger<TrackIdentificationService> logger)
{
    private const double MinCandidateScore = 0.4;
    private const int MaxCandidates = 3;
    private const double TagFallbackThreshold = 0.5;

    internal void ClearCache()
    {
        fingerprintService.ClearSessionCache();
    }

    internal Task<string> GetFirstReleaseDateAsync(
        string releaseGroupId, string releaseId, CancellationToken ct = default)
    {
        return fingerprintService.GetFirstReleaseDateAsync(releaseGroupId, releaseId, ct);
    }

    internal IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId) =>
        fingerprintService.GetCachedReleaseGroupGenres(releaseGroupId);

    // Reads all written sidecars for the album's tracks, aggregates genres by frequency,
    // and persists them to the Album.Genres column in the database.
    internal async Task UpdateAlbumGenresFromSidecarsAsync(
        AlbumId albumId,
        IReadOnlyList<string> absoluteTrackPaths,
        CancellationToken ct = default)
    {
        var allGenres = new List<string>();
        foreach (var path in absoluteTrackPaths)
        {
            ct.ThrowIfCancellationRequested();
            var sidecar = await TrackSidecarStore.ReadAsync(path);
            if (sidecar is not null)
            {
                allGenres.AddRange(sidecar.Genres);
            }
        }

        var aggregated = allGenres
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        if (aggregated.Count == 0)
        {
            return;
        }

        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is null)
            {
                return;
            }

            album.Genres = aggregated;
            await repo.AddOrUpdateAsync(album);

            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to update genres for album {Id}", albumId);
        }
    }

    internal async Task IdentifyTracksAsync(
        IReadOnlyList<string> absolutePaths,
        MediaPoolItem? pool,
        bool forceRescan,
        Action<FileScanResult>? onResult,
        CancellationToken ct = default)
    {
        await Parallel.ForEachAsync(absolutePaths,
            new ParallelOptions { MaxDegreeOfParallelism = 1, CancellationToken = ct },
            async (path, token) =>
            {
                var result = await IdentifyFileAsync(path, pool, forceRescan, token);
                onResult?.Invoke(result);
            });
    }

    internal async Task<FileIndexStatus> IndexFileAsync(
        string absolutePath,
        MediaPoolItem pool,
        CancellationToken ct = default)
    {
        var tags = ReadCurrentTags(absolutePath);
        ct.ThrowIfCancellationRequested();

        var sidecar = await LoadSidecarAsync(absolutePath);

        // Write a baseline sidecar from tags so the per-album scan and sidecar editor
        // always have something to work from, even before MusicBrainz identification.
        if (sidecar is null)
        {
            await TrackSidecarStore.WriteAsync(absolutePath, new Models.TrackSidecar
            {
                MbRecordingId = tags.MbRecordingId,
                Title = tags.Title,
                Artist = tags.Artist,
                Album = tags.Album,
                Year = tags.Year,
                TrackNumber = tags.TrackNumber,
                DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
                Confidence = 0,
                FingerprintedAt = DateTimeOffset.UtcNow,
                Genres = [..tags.Genres]
            });
        }

        var name = sidecar?.Title is { Length: > 0 } st ? st
            : tags.Title is { Length: > 0 } tt ? tt
            : Path.GetFileNameWithoutExtension(absolutePath);

        var trackIndex = sidecar is { TrackNumber: > 0 } sr ? sr.TrackNumber
            : tags.TrackNumber > 0 ? (int)tags.TrackNumber : 0;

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

        var relativePath = Path.GetRelativePath(pool.RootPath, absolutePath);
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
            var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            await repo.UpsertUnassignedTrackAsync(track);
            return sidecar is not null ? FileIndexStatus.FromSidecar : FileIndexStatus.FromTags;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to index '{File}'", absolutePath);
            return FileIndexStatus.Failed;
        }
    }

    internal async Task<FileScanResult> IdentifyFileAsync(
        string absolutePath,
        MediaPoolItem? pool,
        bool forceRescan,
        CancellationToken ct = default)
    {
        var tags = ReadCurrentTags(absolutePath);

        ct.ThrowIfCancellationRequested();

        var recording = !forceRescan ? await LoadSidecarAsync(absolutePath) : null;

        ct.ThrowIfCancellationRequested();

        if (recording is not null &&
            AdjustedConfidence(recording, tags.Title, tags.Artist) < TagFallbackThreshold)
        {
            recording = null;
        }

        // Per-album scan (forceRescan) always goes straight to fingerprinting so the result
        // is written as the proposed sidecar for user review. Tag-based search is only used
        // for the non-forceRescan path when no sidecar exists.
        if (recording is null && !forceRescan && HasSufficientTags(tags))
        {
            recording = await TagBasedLookupAsync(tags, ct);
        }

        if (recording is null)
        {
            if (string.IsNullOrWhiteSpace(settings.AcoustIdApiKey))
            {
                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, FileScanStatus.Failed,
                    "No AcoustID API key configured — add one in the Media Management settings");
            }

            var (fpResult, fpFailed) = await FingerprintAndLookupAsync(absolutePath, tags, ct);
            if (fpResult is null)
            {
                string? reason;
                FileScanStatus status;
                if (fpFailed)
                {
                    status = FileScanStatus.Failed;
                    reason = !fingerprintService.FpcalcAvailable
                        ? "fpcalc is not installed — run: sudo apt install libchromaprint-tools"
                        : "Fingerprinting failed — the file may be corrupt or in an unsupported format";
                }
                else
                {
                    status = FileScanStatus.NoMatch;
                    reason = "No match found in AcoustID or MusicBrainz";
                }

                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, status, reason);
            }

            var fpReleases = await fingerprintService.SearchRecordingReleasesAsync(fpResult.Title, fpResult.Artist, ct);
            if (fpReleases.Count > 0)
            {
                var existingIds = fpResult.ReleaseCandidates.Select(r => r.MbReleaseId).ToHashSet();
                var extra = fpReleases.Where(r => !existingIds.Contains(r.MbReleaseId)).ToList();
                recording = extra.Count > 0
                    ? fpResult with { ReleaseCandidates = [..fpResult.ReleaseCandidates, ..extra] }
                    : fpResult;
            }
            else
            {
                recording = fpResult;
            }
        }

        if (recording is null)
        {
            return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, FileScanStatus.NoMatch);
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

    private async Task<MusicBrainzRecording?> TagBasedLookupAsync(
        TagData tags, CancellationToken ct)
    {
        var releases = await fingerprintService.SearchRecordingReleasesAsync(tags.Title, tags.Artist, ct);
        if (releases.Count == 0)
        {
            return null;
        }

        return new MusicBrainzRecording(
            string.Empty,
            tags.Title,
            tags.Artist,
            string.Empty,
            tags.Year,
            (int)tags.TrackNumber,
            1.0,
            releases,
            []);
    }

    private async Task<(MusicBrainzRecording? Result, bool FingerprintFailed)> FingerprintAndLookupAsync(
        string filePath, TagData tags, CancellationToken ct)
    {
        MusicBrainzRecording? result = null;
        var fingerprintFailed = false;

        var fp = await fingerprintService.GetFingerprintAsync(filePath, ct);
        if (fp is not null)
        {
            var candidates =
                await fingerprintService.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration, ct);
            var allRecordings = new List<MusicBrainzRecording>();

            foreach (var (mbId, score) in candidates)
            {
                if (score < MinCandidateScore || allRecordings.Count >= MaxCandidates)
                {
                    break;
                }

                var recording = await fingerprintService.LookupMusicBrainzAsync(mbId, score, ct);
                if (recording is null)
                {
                    continue;
                }

                allRecordings.Add(recording);

                var best = allRecordings.OrderByDescending(r => CombinedScore(r, tags.Title, tags.Artist)).First();
                if (AdjustedConfidence(best, tags.Title, tags.Artist) >= settings.MinimumConfidence)
                {
                    break;
                }
            }

            if (allRecordings.Count > 0)
            {
                var primary = allRecordings
                    .OrderByDescending(r => CombinedScore(r, tags.Title, tags.Artist))
                    .First();

                var sameTrackReleases = allRecordings
                    .Where(r => TokenOverlap(r.Title, primary.Title) >= 0.5)
                    .SelectMany(r => r.ReleaseCandidates)
                    .GroupBy(rc => rc.MbReleaseId)
                    .Select(g => g.First())
                    .ToList();

                result = primary with
                {
                    Confidence = AdjustedConfidence(primary, tags.Title, tags.Artist),
                    ReleaseCandidates = sameTrackReleases.Count > primary.ReleaseCandidates.Count
                        ? sameTrackReleases
                        : primary.ReleaseCandidates
                };
            }
        }
        else
        {
            fingerprintFailed = true;
            logger.LogWarning("Fingerprint failed for '{FilePath}'", filePath);
        }

        if (result is null)
        {
            return (null, fingerprintFailed);
        }

        return (result, fingerprintFailed);
    }

    private async Task UpsertUnassignedTrackAsync(
        string absolutePath, MediaPoolItem pool, MusicBrainzRecording recording, TagData tags)
    {
        try
        {
            var relativePath = Path.GetRelativePath(pool.RootPath, absolutePath);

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
            var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            await repo.UpsertUnassignedTrackAsync(track);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to upsert track for '{File}'", absolutePath);
        }
    }

    private static TagData ReadCurrentTags(string filePath)
    {
        try
        {
            using var tf = File.Create(filePath);
            if (tf is null)
            {
                return TagData.Empty;
            }

            var artist = tf.Tag.FirstAlbumArtist is { Length: > 0 } aa
                ? aa
                : tf.Tag.FirstPerformer ?? string.Empty;

            var genres = tf.Tag.Genres is { Length: > 0 } g
                ? (IReadOnlyList<string>)g.Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
                : [];

            return new TagData(
                tf.Tag.Title ?? string.Empty,
                artist,
                tf.Tag.Album ?? string.Empty,
                tf.Tag.Year,
                tf.Tag.Track,
                tf.Tag.Disc,
                tf.Tag.MusicBrainzTrackId ?? string.Empty,
                genres);
        }
        catch
        {
            return TagData.Empty;
        }
    }

    private static async Task<MusicBrainzRecording?> LoadSidecarAsync(string filePath)
    {
        var sidecar = await TrackSidecarStore.ReadAsync(filePath);
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId))
        {
            return null;
        }

        var best = sidecar.ReleaseCandidates.Count > 0 ? sidecar.ReleaseCandidates[0] : null;
        var year = sidecar.Year > 0 ? sidecar.Year
            : best?.ReleaseDate is { Length: >= 4 } date && uint.TryParse(date[..4], out var y) ? y : 0;

        return new MusicBrainzRecording(
            sidecar.MbRecordingId, sidecar.Title, sidecar.Artist,
            sidecar.Album, year, (int)sidecar.TrackNumber,
            sidecar.Confidence, sidecar.ReleaseCandidates, sidecar.Genres);
    }

    private static Task WriteSidecarAsync(string filePath, MusicBrainzRecording recording, TagData tags)
    {
        return TrackSidecarStore.WriteAsync(filePath, new Models.TrackSidecar
        {
            MbRecordingId = recording.MbRecordingId,
            Title = recording.Title,
            Artist = recording.Artist,
            Album = !string.IsNullOrEmpty(tags.Album) ? tags.Album : recording.Album,
            Year = tags.Year > 0 ? tags.Year : recording.Year,
            TrackNumber = tags.TrackNumber > 0 ? tags.TrackNumber : (uint)recording.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Confidence = recording.Confidence,
            FingerprintedAt = DateTimeOffset.UtcNow,
            ReleaseCandidates = [..recording.ReleaseCandidates],
            Genres = [..recording.Genres]
        });
    }

    private static bool HasSufficientTags(TagData tags)
    {
        return !string.IsNullOrEmpty(tags.MbRecordingId) ||
               (!string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist));
    }

    private static double CombinedScore(MusicBrainzRecording recording, string existingTitle, string existingArtist)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(existingTitle);
        var hasArtist = !string.IsNullOrWhiteSpace(existingArtist);
        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(existingTitle, recording.Title) : 0.5;
        var artistSim = hasArtist ? TokenOverlap(existingArtist, recording.Artist) : 0.5;
        return recording.Confidence * 0.6 + (titleSim + artistSim) / 2.0 * 0.4;
    }

    private static double AdjustedConfidence(
        MusicBrainzRecording recording, string existingTitle, string existingArtist)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(existingTitle);
        var hasArtist = !string.IsNullOrWhiteSpace(existingArtist);
        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(existingTitle, recording.Title) : 1.0;
        var artistSim = hasArtist ? TokenOverlap(existingArtist, recording.Artist) : 1.0;
        return recording.Confidence * (0.5 + (titleSim + artistSim) / 2.0 * 0.5);
    }

    private static double TokenOverlap(string a, string b)
    {
        var sep = new[] { ' ', '-', '_', '.', ',', '\'', '(', ')' };
        var aWords = a.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bWords = b.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries);
        if (aWords.Count == 0)
        {
            return 0;
        }

        return (double)bWords.Count(w => aWords.Contains(w)) / Math.Max(aWords.Count, bWords.Length);
    }

    private record TagData(
        string Title,
        string Artist,
        string Album,
        uint Year,
        uint TrackNumber,
        uint DiscNumber,
        string MbRecordingId,
        IReadOnlyList<string> Genres)
    {
        public static readonly TagData Empty = new(
            string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty, []);
    }
}