// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Integrations.MusicBrainz;
using Audora.Core.Events;
using Audora.Core.MessageBus;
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

internal record FileScanResult(
    string FilePath,
    string TagTitle,
    string TagArtist,
    MusicBrainzRecording? Recording,
    FileScanStatus Status);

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

    internal async Task IdentifyTracksAsync(
        IReadOnlyList<string> absolutePaths,
        MediaPoolItem? pool,
        bool forceRescan,
        Action<FileScanResult>? onResult,
        CancellationToken ct = default,
        bool writeSidecars = true)
    {
        await Parallel.ForEachAsync(absolutePaths,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            async (path, token) =>
            {
                var result = await IdentifyFileAsync(path, pool, forceRescan, token, writeSidecars);
                onResult?.Invoke(result);
            });
    }

    internal async Task<FileScanResult> IdentifyFileAsync(
        string absolutePath,
        MediaPoolItem? pool,
        bool forceRescan,
        CancellationToken ct = default,
        bool writeSidecars = true)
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

        if (recording is null)
        {
            if (HasSufficientTags(tags))
            {
                recording = await TagBasedLookupAsync(absolutePath, tags, ct, writeSidecars);
            }
            else if (string.IsNullOrWhiteSpace(settings.AcoustIdApiKey))
            {
                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, FileScanStatus.Failed);
            }
            else
            {
                var (fpResult, fpFailed) = await FingerprintAndLookupAsync(absolutePath, tags, ct, writeSidecars);
                if (fpResult is null)
                {
                    var status = fpFailed ? FileScanStatus.Failed : FileScanStatus.NoMatch;
                    return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, status);
                }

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

        messageBus.Publish(new TrackFingerprintedEvent(absolutePath, recording.MbRecordingId));

        var scanStatus = recording.Confidence >= settings.MinimumConfidence
            ? FileScanStatus.Matched
            : FileScanStatus.LowConfidence;

        return new FileScanResult(absolutePath, tags.Title, tags.Artist, recording, scanStatus);
    }

    private async Task<MusicBrainzRecording?> TagBasedLookupAsync(
        string filePath, TagData tags, CancellationToken ct, bool writeSidecars)
    {
        var mbResult = await fingerprintService.SearchByTagsAsync(
            tags.Title, tags.Artist, tags.Album, tags.MbRecordingId, ct);

        MusicBrainzRecording recording;

        if (mbResult is not null && !IsFundamentalMismatch(tags, mbResult))
        {
            recording = mbResult with
            {
                Title = !string.IsNullOrEmpty(tags.Title) ? tags.Title : mbResult.Title,
                Artist = !string.IsNullOrEmpty(tags.Artist) ? tags.Artist : mbResult.Artist,
                Confidence = 0.95
            };
        }
        else
        {
            recording = new MusicBrainzRecording(
                tags.MbRecordingId, tags.Title, tags.Artist,
                tags.Album, tags.Year, (int)tags.TrackNumber, 0.9, []);
        }

        if (writeSidecars)
        {
            await WriteSidecarAsync(filePath, recording, tags);
        }

        return recording;
    }

    private async Task<(MusicBrainzRecording? Result, bool FingerprintFailed)> FingerprintAndLookupAsync(
        string filePath, TagData tags, CancellationToken ct, bool writeSidecars)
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

        if (result is null || result.Confidence < TagFallbackThreshold)
        {
            var tagResult = await fingerprintService.SearchByTagsAsync(
                tags.Title, tags.Artist, tags.Album, tags.MbRecordingId, ct);
            if (tagResult is not null && (result is null || tagResult.Confidence > result.Confidence))
            {
                result = tagResult;
            }
        }

        if (result is null)
        {
            return (null, fingerprintFailed);
        }

        if (writeSidecars)
        {
            await WriteSidecarAsync(filePath, result, tags);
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

            return new TagData(
                tf.Tag.Title ?? string.Empty,
                artist,
                tf.Tag.Album ?? string.Empty,
                tf.Tag.Year,
                tf.Tag.Track,
                tf.Tag.Disc,
                tf.Tag.MusicBrainzTrackId ?? string.Empty);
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
            sidecar.Confidence, sidecar.ReleaseCandidates);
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
            ReleaseCandidates = [..recording.ReleaseCandidates]
        });
    }

    private static bool HasSufficientTags(TagData tags)
    {
        return !string.IsNullOrEmpty(tags.MbRecordingId) ||
               (!string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist));
    }

    private static bool IsFundamentalMismatch(TagData tags, MusicBrainzRecording mb)
    {
        return TokenOverlap(tags.Title, mb.Title) < 0.3 && TokenOverlap(tags.Artist, mb.Artist) < 0.3;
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
        string MbRecordingId)
    {
        public static readonly TagData Empty = new(
            string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty);
    }
}