// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Album.Plugin.Extensions;
using Album.Plugin.Data.Models;
using Models = Album.Plugin.Data.Models;
using Album.Plugin.Data.Repository;
using Album.Plugin.Settings;
using Album.Plugin.Integrations.MusicBrainz;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using File = TagLib.File;

namespace Album.Plugin.Services.Scan;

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

public sealed class TrackScanService(
    FingerprintService fingerprintService,
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    MediaScanSettings settings,
    ILogger<TrackScanService> logger)
{
    private const double MinCandidateScore = 0.4;
    private const int MaxCandidates = 3;
    private const double TagFallbackThreshold = 0.5;

    internal void ClearCache()
    {
        fingerprintService.ClearSessionCache();
    }

    // ── Fast-scan path ──────────────────────────────────────────────────────
    // Recursively scans a directory tree, creating and updating Album entities
    // from tag metadata. No fingerprinting; uses any existing sidecar only to
    // pick up a previously-resolved MbRecordingId.

    internal async Task ScanDirectoryAsync(
        AlbumRepository albumRepository,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }

        foreach (var filePath in Directory.GetFiles(absolutePath))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanFileForAlbumAsync(albumRepository, pool, filePath, newAlbums, errors, cacheAlbum, ct);
            }
            catch (Exception ex)
            {
                errors.Add($"Error processing file '{filePath}': {ex.Message}");
                logger.LogError(ex, "Album scan failed for file {FilePath}", filePath);
            }
        }

        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanDirectoryAsync(albumRepository, pool, directoryPath, newAlbums, errors, cacheAlbum, ct);
            }
            catch (Exception ex)
            {
                errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
                logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directoryPath);
            }
        }
    }

    private async Task ScanFileForAlbumAsync(
        AlbumRepository albumRepository,
        MediaPool pool,
        string filePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken ct)
    {
        if (!FileTypes.IsSupportedFile(filePath) || FileTypes.IsArtworkFile(filePath))
        {
            return;
        }

        messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var fileInfo = new FileInfo(filePath);
        var albumName = fileInfo.Directory?.Name ?? "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;

        var relativeFilePath = Path.GetRelativePath(pool.RootPath, filePath);
        var trackDirectory = Path.GetDirectoryName(relativeFilePath) ?? string.Empty;
        var track = new AlbumTrack(relativeFilePath);

        // TagLib can hang on corrupt or network-backed files; enforce a hard timeout.
        using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await Task.Run(() =>
            {
                using var metadata = File.Create(new ReadOnlyFileAbstraction(filePath));
                if (metadata is null)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(metadata.Tag.Album))
                {
                    albumName = metadata.Tag.Album;
                }

                year = metadata.Tag.Year;
                disc = metadata.Tag.Disc;
                var likelyArtist = metadata.Tag.GetLikelyArtist();
                if (!string.IsNullOrWhiteSpace(likelyArtist))
                {
                    artistName = likelyArtist;
                }

                track.Name = metadata.Tag.Title ?? track.Name;
                track.Index = (int)metadata.Tag.Track;
                track.DiscNumber = (int)metadata.Tag.Disc;
                track.Duration = metadata.Properties.Duration;
                track.MbRecordingId = metadata.Tag.MusicBrainzTrackId;
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        var sidecar = await TrackSidecarStore.ReadAsync(filePath);
        if (sidecar is not null)
        {
            track.Sidecar = sidecar;
            if (string.IsNullOrEmpty(track.MbRecordingId) && !string.IsNullOrEmpty(sidecar.MbRecordingId))
            {
                track.MbRecordingId = sidecar.MbRecordingId;
            }
        }

        var artist = await albumRepository.FindOrCreateArtistAsync(artistName);
        track.MediaPoolId = pool.Id;

        var album = await albumRepository.FindAlbumByTagsAsync(albumName, artist.Id);
        if (album is null && !string.IsNullOrEmpty(trackDirectory))
        {
            album = await albumRepository.FindAlbumByNameInDirectoryAsync(albumName, trackDirectory);
        }

        var added = false;
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year) { ArtistId = artist.Id };
            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        // Deduplicate by relative file path.
        var existingTrack = album.Tracks.FirstOrDefault(t => t.FilePath == track.FilePath);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }
        else
        {
            existingTrack.Name = track.Name;
            existingTrack.Index = track.Index;
            existingTrack.DiscNumber = track.DiscNumber;
            existingTrack.Duration = track.Duration;
            existingTrack.MbRecordingId = track.MbRecordingId;
        }

        var removedTrackIds = await albumRepository.AddOrUpdateAsync(album);
        if (removedTrackIds.Count > 0)
        {
            messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToArray()));
        }

        // Detach before mutating paths. Without this, EF's identity map returns this same
        // object on the next FindAlbumByTagsAsync call (for the next track in the same album),
        // and the subsequent SaveChanges would write the absolute paths back to the DB.
        albumRepository.Detach(album);

        foreach (var t in album.Tracks)
        {
            if (!Path.IsPathRooted(t.FilePath))
            {
                t.FilePath = Path.Combine(pool.RootPath, t.FilePath);
            }
        }

        cacheAlbum(album);

        if (added)
        {
            newAlbums.Add(album);
            messageBus.Publish(new AlbumAddedEvent(album));
        }
        else
        {
            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    // ── Fingerprint path ────────────────────────────────────────────────────
    // Identifies a single file via sidecar, tag lookup, or AcoustID fingerprint.
    // Creates an unassigned Track record in the DB when a pool is provided.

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

        if (recording is null)
        {
            if (HasSufficientTags(tags))
            {
                recording = await TagBasedLookupAsync(absolutePath, tags, ct);
            }
            else if (!settings.UseMusicBrainz || string.IsNullOrWhiteSpace(settings.AcoustIdApiKey))
            {
                return new FileScanResult(absolutePath, tags.Title, tags.Artist, null, FileScanStatus.Failed);
            }
            else
            {
                var (fpResult, fpFailed) = await FingerprintAndLookupAsync(absolutePath, tags, ct);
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
        string filePath, TagData tags, CancellationToken ct)
    {
        var mbResult = settings.UseMusicBrainz
            ? await fingerprintService.SearchByTagsAsync(tags.Title, tags.Artist, tags.Album, tags.MbRecordingId, ct)
            : null;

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

        await WriteSidecarAsync(filePath, recording, tags);
        return recording;
    }

    private async Task<(MusicBrainzRecording? Result, bool FingerprintFailed)> FingerprintAndLookupAsync(
        string filePath, TagData tags, CancellationToken ct)
    {
        MusicBrainzRecording? result = null;
        var fingerprintFailed = false;

        var fp = await fingerprintService.GetFingerprintAsync(filePath, ct);
        if (fp is not null)
        {
            var candidates = await fingerprintService.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration, ct);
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

        await WriteSidecarAsync(filePath, result, tags);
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
                // best-effort duration read
            }

            var track = new AlbumTrack(relativePath)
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

    // ── Shared helpers ──────────────────────────────────────────────────────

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
        return TrackSidecarStore.WriteAsync(filePath, new TrackSidecar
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

    private static double AdjustedConfidence(MusicBrainzRecording recording, string existingTitle,
        string existingArtist)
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

    private sealed class ReadOnlyFileAbstraction(string path) : File.IFileAbstraction
    {
        public string Name => path;
        public Stream ReadStream => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        public Stream WriteStream => throw new NotSupportedException();

        public void CloseStream(Stream stream)
        {
            stream.Close();
        }
    }
}